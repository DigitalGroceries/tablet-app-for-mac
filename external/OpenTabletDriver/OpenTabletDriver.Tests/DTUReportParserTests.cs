using OpenTabletDriver.Configurations.Parsers.Wacom.DTU;
using OpenTabletDriver.Plugin.Tablet;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>
    /// Tablet App for Mac (Version 35, TASKS #337): Wacom DTU (wacom_dtu_irq) 8-byte pen reports
    /// built by hand from Linux drivers/hid/wacom_wac.c.
    /// </summary>
    public class DTUReportParserTests
    {
        private static readonly DTUReportParser Parser = new();

        private static byte[] DtuReport(byte flags, ushort x, ushort y, byte pLow, byte pHigh) =>
        [
            0x02,
            flags,
            (byte)(x & 0xFF),
            (byte)(x >> 8),
            (byte)(y & 0xFF),
            (byte)(y >> 8),
            pLow,
            pHigh
        ];

        [Fact]
        public void Masks_stray_high_bits_in_data7_and_reads_position_pressure_eraser_and_both_buttons()
        {
            // flags: proximity (0x20) | upper button (0x10) | eraser tip (0x04) | lower button (0x02)
            // data[7] = 0xC1 (stray bits 0x80|0x40 + pressure bit 8 = 0x01) -> pressure must be 0x1FF (511)
            var raw = DtuReport(0x20 | 0x10 | 0x04 | 0x02, 34623, 19553, 0xFF, 0xC1);

            var report = Assert.IsType<DTUTabletReport>(Parser.Parse(raw));
            Assert.Equal(34623f, report.Position.X);
            Assert.Equal(19553f, report.Position.Y);
            Assert.Equal(511u, report.Pressure);
            Assert.True(report.Eraser);
            Assert.Equal(new[] { true, true }, report.PenButtons);
            Assert.True(report.NearProximity);
        }

        [Fact]
        public void Pen_tip_bit0_passes_9bit_pressure_and_strips_all_upper_bits_of_data7()
        {
            // data[1]: proximity (0x20) | pen tip (0x01); data[7] = 0xFE (all high bits set, bit 0 clear) -> 0x42 (66)
            var raw = DtuReport(0x20 | 0x01, 12345, 6789, 0x42, 0xFE);

            var report = Assert.IsType<DTUTabletReport>(Parser.Parse(raw));
            Assert.Equal(12345f, report.Position.X);
            Assert.Equal(6789f, report.Position.Y);
            Assert.Equal(66u, report.Pressure);
            Assert.False(report.Eraser);
            Assert.Equal(new[] { false, false }, report.PenButtons);
            Assert.True(report.NearProximity);
        }

        [Fact]
        public void Hover_with_tip_bits_clear_zeroes_pressure_even_if_pressure_bytes_are_nonzero()
        {
            // data[1]: proximity (0x20) only -> tip = (data[1] & 0x05) == 0 -> pressure must be 0
            var raw = DtuReport(0x20, 5000, 4000, 0x80, 0x01);

            var report = Assert.IsType<DTUTabletReport>(Parser.Parse(raw));
            Assert.Equal(5000f, report.Position.X);
            Assert.Equal(4000f, report.Position.Y);
            Assert.Equal(0u, report.Pressure);
            Assert.False(report.Eraser);
        }

        [Fact]
        public void Eraser_on_bit3_alone_sets_eraser_and_keeps_pressure_zero_while_hovering()
        {
            // wacom_dtu_irq: eraser = data[1] & 0x0c, tip = data[1] & 0x05
            // Bit 3 (0x08) alone is eraser hovering (not touching)
            var raw = DtuReport(0x20 | 0x08, 1000, 2000, 0x33, 0x81);

            var report = Assert.IsType<DTUTabletReport>(Parser.Parse(raw));
            Assert.True(report.Eraser);
            Assert.Equal(0u, report.Pressure);
            Assert.Equal(new[] { false, false }, report.PenButtons);
        }

        [Theory]
        [InlineData(0x20 | 0x02, true, false, false, 0u)]
        [InlineData(0x20 | 0x10, false, true, false, 0u)]
        [InlineData(0x20 | 0x04, false, false, true, 0x110u)]          // eraser tip (bit 2 -> eraser & tip)
        [InlineData(0x20 | 0x08 | 0x04, false, false, true, 0x110u)]   // eraser hover + tip (0x0c)
        public void Reads_buttons_eraser_and_tip_bits_independently(byte flags, bool btn0, bool btn1, bool eraser, uint expectedPressure)
        {
            var raw = DtuReport(flags, 1000, 2000, 0x10, 0x81);

            var report = Assert.IsType<DTUTabletReport>(Parser.Parse(raw));
            Assert.Equal(expectedPressure, report.Pressure);
            Assert.Equal(new[] { btn0, btn1 }, report.PenButtons);
            Assert.Equal(eraser, report.Eraser);
        }

        [Fact]
        public void Proximity_bit5_clear_returns_out_of_range_report()
        {
            // Bit 5 (0x20) clear -> OutOfRangeReport, even if other flag or pressure bytes are non-zero
            var raw = DtuReport(0x01 | 0x02 | 0x04 | 0x10, 1234, 5678, 0xFF, 0x01);

            var report = Assert.IsType<OutOfRangeReport>(Parser.Parse(raw));
            Assert.Same(raw, report.Raw);
        }

        [Fact]
        public void Short_report_is_passed_through_as_plain_device_report()
        {
            var raw = new byte[] { 0x02, 0x20, 0x00 };

            Assert.IsType<DeviceReport>(Parser.Parse(raw));
        }
    }
}
