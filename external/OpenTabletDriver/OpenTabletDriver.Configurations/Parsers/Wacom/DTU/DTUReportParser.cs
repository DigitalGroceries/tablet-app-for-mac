using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using OpenTabletDriver.Plugin.Tablet;

namespace OpenTabletDriver.Configurations.Parsers.Wacom.DTU
{
    /// <summary>
    /// Tablet App for Mac (Version 35, TASKS #337): Wacom DTU signature displays (DTU-1631).
    /// Byte layout from the Linux Wacom driver (drivers/hid/wacom_wac.c, wacom_dtu_irq):
    /// 8-byte report, byte 1 flags (proximity 0x20, pen buttons 0x02/0x10, eraser 0x0c,
    /// tip/touch 0x05), X LE16 at byte 2, Y LE16 at byte 4, 9-bit pressure
    /// (((data[7] &amp; 0x01) &lt;&lt; 8) | data[6]).
    /// <para/>Modified for Tablet App for Mac: not part of OpenTabletDriver 0.6.8-rc1.
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public class DTUReportParser : IReportParser<IDeviceReport>
    {
        public virtual IDeviceReport Parse(byte[] report)
        {
            if (report.Length < 8)
                return new DeviceReport(report);

            if (!report[1].IsBitSet(5))
                return new OutOfRangeReport(report);

            return new DTUTabletReport(report);
        }
    }

    public struct DTUTabletReport : ITabletReport, IEraserReport, IProximityReport
    {
        public DTUTabletReport(byte[] report)
        {
            Raw = report;

            Position = new Vector2
            {
                X = Unsafe.ReadUnaligned<ushort>(ref report[2]),
                Y = Unsafe.ReadUnaligned<ushort>(ref report[4])
            };

            bool tip = (report[1] & 0x05) != 0;
            Pressure = tip ? (uint)(((report[7] & 0x01) << 8) | report[6]) : 0u;

            PenButtons =
            [
                report[1].IsBitSet(1),
                report[1].IsBitSet(4),
            ];

            Eraser = (report[1] & 0x0C) != 0;
            NearProximity = report[1].IsBitSet(5);
            HoverDistance = 0;
        }

        public byte[] Raw { set; get; }
        public Vector2 Position { set; get; }
        public uint Pressure { set; get; }
        public bool[] PenButtons { set; get; }
        public bool Eraser { set; get; }
        public bool NearProximity { set; get; }
        public uint HoverDistance { set; get; }
    }
}
