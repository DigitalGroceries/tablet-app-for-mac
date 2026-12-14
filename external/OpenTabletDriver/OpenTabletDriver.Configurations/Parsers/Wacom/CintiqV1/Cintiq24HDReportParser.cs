using System.Diagnostics.CodeAnalysis;
using OpenTabletDriver.Plugin.Tablet;
using OpenTabletDriver.Plugin.Tablet.Wheel;

namespace OpenTabletDriver.Configurations.Parsers.Wacom.CintiqV1
{
    /// <summary>
    /// Cintiq 24HD (DTK-2400) and Cintiq 24HD touch (DTH-2400): the pen as <see cref="CintiqV1ReportParser"/>, and the
    /// 24HD's own pad report, read the way the Linux Wacom driver reads it (wacom_wac.c, wacom_intuos_pad, WACOM_24HD):
    /// buttons 1–8 are data[6], buttons 9–16 are data[8], the two touch rings are data[1] and data[2] (bit 7 = finger on
    /// the ring, bits 0–6 = position 0–71), and the three top keys sit on a small touch strip: info = data[3] &amp; 0x1C,
    /// settings (on the touch model: touch on/off) = data[4] &amp; 0x07, on-screen keyboard = data[4] &amp; 0xE0.
    /// <para/>Modified for Tablet App for Mac (Version 35, TASKS #337): not part of OpenTabletDriver 0.6.8. OpenTabletDriver
    /// pull request 5115 adds the 24HD by changing the shared <see cref="CintiqV1AuxReport"/>; this parser leaves that
    /// report alone, so the Cintiq 21UX and 22HD buttons don't move.
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public class Cintiq24HDReportParser : CintiqV1ReportParser
    {
        public override IDeviceReport Parse(byte[] report)
        {
            return report.Length >= 9 && report[0] == 0x0C ? new Cintiq24HDAuxReport(report) : base.Parse(report);
        }
    }

    /// <summary>The Cintiq 24HD pad report: 16 ExpressKeys, 3 top keys and 2 touch rings.</summary>
    public struct Cintiq24HDAuxReport : IAuxReport, IAbsoluteWheelReport
    {
        public Cintiq24HDAuxReport(byte[] report)
        {
            Raw = report;
            var left = report[6];
            var right = report[8];
            AuxButtons =
            [
                left.IsBitSet(0), left.IsBitSet(1), left.IsBitSet(2), left.IsBitSet(3),
                left.IsBitSet(4), left.IsBitSet(5), left.IsBitSet(6), left.IsBitSet(7),
                right.IsBitSet(0), right.IsBitSet(1), right.IsBitSet(2), right.IsBitSet(3),
                right.IsBitSet(4), right.IsBitSet(5), right.IsBitSet(6), right.IsBitSet(7),
                (report[3] & 0x1C) != 0, // i-button
                (report[4] & 0x07) != 0, // settings button (touch on/off on the DTH-2400)
                (report[4] & 0xE0) != 0, // on-screen keyboard button
            ];
            AnalogPositions = [Ring(report[1]), Ring(report[2])];
        }

        static uint? Ring(byte value) => (value & 0x80) != 0 ? (uint)(value & 0x7F) : null;

        public byte[] Raw { set; get; }
        public bool[] AuxButtons { set; get; }
        public uint?[] AnalogPositions { set; get; }
    }
}
