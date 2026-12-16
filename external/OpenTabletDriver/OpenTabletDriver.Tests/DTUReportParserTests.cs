using OpenTabletDriver.Configurations.Parsers.Wacom.PTU;
using OpenTabletDriver.Plugin.Tablet;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>
    /// Tablet App for Mac (Version 35, TASKS #337): Wacom DTU-1631 (0xF0) and DTU-2231 (0xCE)
    /// 8-byte pen reports built by hand from Linux drivers/hid/wacom_wac.c (wacom_dtu_irq).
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
            // flags: proximity (0x20) | upper button (0x10) | eraser (0x04) | lower button (0x02)
            // data[7] has stray high bits (0x80 | 0x40) alongside pressure bit 8 (0x01) -> pressure must be 0x1FF (511)
            var raw = DtuReport(0x20 | 0x10 | 0x04 | 0x02, 34623, 19553, 0xFF, 0xC1);

            var report = Assert.IsType<PTUTabletReport>(Parser.Parse(raw));
            Assert.Equal(34623f, report.Position.X);
            Assert.Equal(19553f, report.Position.Y);
            Assert.Equal(511u, report.Pressure);
            Assert.True(report.Eraser);
            Assert.Equal(new[] { true, true }, report.PenButtons);
            Assert.True(report.NearProximity);
        }

        [Fact]
        public void Stray_high_bits_with_bit0_clear_keep_only_low_byte_pressure()
        {
            // data[7] = 0xFE (every high bit set, bit 0 clear) -> pressure must be data[6] (0x42 = 66)
            var raw = DtuReport(0x20 | 0x01, 47864, 27011, 0x42, 0xFE);

            var report = Assert.IsType<PTUTabletReport>(Parser.Parse(raw));
            Assert.Equal(47864f, report.Position.X);
            Assert.Equal(27011f, report.Position.Y);
            Assert.Equal(66u, report.Pressure);
            Assert.False(report.Eraser);
            Assert.Equal(new[] { false, false }, report.PenButtons);
            Assert.True(report.NearProximity);
        }

        [Theory]
        [InlineData(0x20 | 0x02, true, false, false)]
        [InlineData(0x20 | 0x10, false, true, false)]
        [InlineData(0x20 | 0x08, false, false, true)]   // wacom_dtu_irq: eraser = data[1] & 0x0c
        public void Reads_each_button_and_eraser_bit_independently(byte flags, bool btn0, bool btn1, bool eraser)
        {
            var raw = DtuReport(flags, 1000, 2000, 0x10, 0x80);

            var report = Assert.IsType<PTUTabletReport>(Parser.Parse(raw));
            Assert.Equal(16u, report.Pressure);
            Assert.Equal(new[] { btn0, btn1 }, report.PenButtons);
            Assert.Equal(eraser, report.Eraser);
        }
    }
}
