using System.Linq;
using OpenTabletDriver.Configurations.Parsers.Wacom.IntuosBluetooth;
using OpenTabletDriver.Configurations.Parsers.Wacom.IntuosV2;
using OpenTabletDriver.Plugin.Tablet;
using OpenTabletDriver.Plugin.Tablet.Wheel;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>
    /// Tablet App for Mac #339 (B. van Rijsbergen, PTH-460): Intuos Pro 2017 over Bluetooth. Reports are built by hand
    /// from the Linux Wacom driver's layout (wacom_intuos_pro2_bt_pen / _pad), 286+ bytes, 7 pen frames of 14 bytes.
    /// </summary>
    public class IntuosProBluetoothParserTests
    {
        private static byte[] Empty(byte id = 0x81) { var d = new byte[361]; d[0] = id; return d; }

        private static void Frame(byte[] d, int i, byte flags, ushort x, ushort y, ushort pressure,
            sbyte tiltX = 0, sbyte tiltY = 0, short rotation = 0, byte distance = 0)
        {
            int at = 1 + i * IntuosProBluetoothReportParser.FrameLength;
            d[at] = flags;
            d[at + 1] = (byte)x; d[at + 2] = (byte)(x >> 8);
            d[at + 3] = (byte)y; d[at + 4] = (byte)(y >> 8);
            d[at + 5] = (byte)pressure; d[at + 6] = (byte)(pressure >> 8);
            d[at + 7] = (byte)tiltX; d[at + 8] = (byte)tiltY;
            d[at + 9] = (byte)rotation; d[at + 10] = (byte)(rotation >> 8);
            d[at + 13] = distance;
        }

        private static readonly IntuosProBluetoothReportParser Parser = new();

        [Fact]
        public void One_pen_frame_reads_every_field()
        {
            var d = Empty();
            // valid, in proximity, near, tip (bit 0), lower button (bit 1)
            Frame(d, 0, 0x80 | 0x40 | 0x20 | 0x01 | 0x02, 31920, 19950, 8191, -20, 35, -300, 12);
            d[IntuosProBluetoothReportParser.KeysByte] = 0b10_0001;

            var r = Assert.IsType<IntuosProBluetoothReport>(Parser.Parse(d));
            Assert.Equal(31920f, r.Position.X);
            Assert.Equal(19950f, r.Position.Y);
            Assert.Equal(8191u, r.Pressure);
            Assert.Equal(-20f, r.Tilt.X);
            Assert.Equal(35f, r.Tilt.Y);
            Assert.Equal(-300, r.Rotation);
            Assert.Equal(12u, r.HoverDistance);
            Assert.True(r.NearProximity);
            Assert.False(r.Eraser);
            Assert.Equal(new[] { true, false }, r.PenButtons);
            Assert.True(r.AuxButtons[0]);
            Assert.True(r.AuxButtons[5]);
            Assert.False(r.AuxButtons[1]);
        }

        [Fact]
        public void Eraser_and_upper_button_are_read()
        {
            var d = Empty();
            Frame(d, 0, 0x80 | 0x40 | 0x10 | 0x04, 100, 200, 0);
            var r = Assert.IsType<IntuosProBluetoothReport>(Parser.Parse(d));
            Assert.True(r.Eraser);
            Assert.Equal(new[] { false, true }, r.PenButtons);
        }

        [Fact]
        public void Several_frames_come_oldest_first_and_a_leaving_frame_is_out_of_range()
        {
            var d = Empty();
            Frame(d, 0, 0xE0, 1, 1, 0);
            Frame(d, 1, 0xE0, 2, 2, 0);
            Frame(d, 2, 0xE0, 3, 3, 0);
            Frame(d, 3, 0x80, 0, 0, 0);   // valid, not in proximity: the pen left

            var m = Assert.IsType<MultiFrameReport>(Parser.Parse(d));
            Assert.Equal(4, m.Frames.Length);
            Assert.Equal(new[] { 1f, 2f, 3f }, new[] { 0, 1, 2 }.Select(i => ((ITabletReport)m.Frames[i]).Position.X));
            Assert.IsType<OutOfRangeReport>(m.Frames[3]);
        }

        [Fact]
        public void All_seven_frames_are_read()
        {
            var d = Empty();
            for (int i = 0; i < 7; i++)
                Frame(d, i, 0xE0, (ushort)(i + 1), 0, 0);
            var m = Assert.IsType<MultiFrameReport>(Parser.Parse(d));
            Assert.Equal(7, m.Frames.Length);
            Assert.Equal(7f, ((ITabletReport)m.Frames[6]).Position.X);
        }

        [Fact]
        public void Without_a_pen_frame_the_keys_centre_and_ring_are_reported()
        {
            var d = Empty(0x80);
            d[IntuosProBluetoothReportParser.KeysByte] = 0b100;
            d[IntuosProBluetoothReportParser.CentreByte] = 0x40;
            d[IntuosProBluetoothReportParser.RingByte] = 0x80 | 10;

            var r = Assert.IsType<IntuosProBluetoothAuxReport>(Parser.Parse(d));
            Assert.True(r.AuxButtons[2]);
            Assert.False(r.AuxButtons[0]);
            Assert.True(r.WheelButtons[0][0]);
            // Same reversed-ring correction as USB (Linux: ring = 71 - ring + 3*72/16, wrapped).
            Assert.Equal(IntuosV2ReversedRingReportParser.Normalise([10u])[0], r.AnalogPositions[0]);
            Assert.Equal((71u - 10u + 13u) % 72u, r.AnalogPositions[0]);
            Assert.IsAssignableFrom<IAbsoluteWheelReport>(r);
        }

        [Fact]
        public void An_untouched_ring_reads_as_no_position()
        {
            var d = Empty();
            d[IntuosProBluetoothReportParser.RingByte] = 10;   // bit 7 clear: not touched
            var r = Assert.IsType<IntuosProBluetoothAuxReport>(Parser.Parse(d));
            Assert.Null(r.AnalogPositions[0]);
            Assert.False(r.WheelButtons[0][0]);
        }

        [Theory]
        [InlineData(0x02, 361)]   // another report id
        [InlineData(0x81, 285)]   // too short for the Pro layout (Linux needs 286)
        public void Other_reports_are_passed_on_as_plain_device_reports(byte id, int length)
        {
            var d = new byte[length];
            d[0] = id;
            Assert.IsType<DeviceReport>(Parser.Parse(d));
        }
    }
}
