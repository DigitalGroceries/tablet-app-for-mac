using OpenTabletDriver.Plugin.Tablet;
using OpenTabletDriver.Plugin.Tablet.Wheel;

namespace OpenTabletDriver.Configurations.Parsers.Wacom.ExpressKeyRemote
{
    /// <summary>
    /// The Wacom ExpressKey Remote (EKR-100, USB receiver VID 0x056A PID 0x0331): one key report, read the way the Linux Wacom
    /// driver reads it (drivers/hid/wacom_wac.c, wacom_remote_irq; report id 17, WACOM_REPORT_REMOTE): its 18 keys are bits
    /// 0-7 of byte 9, bits 0-7 of byte 10 and bits 0-1 of byte 11; its ring is byte 12 (bit 7 set while a finger is on it, the
    /// position in bits 0-6, 1-72, so 0-71 after the driver's minus one). libwacom (data/wacom-ek-remote.tablet: "Ring=A")
    /// says key A, the first bit, is the ring's own centre button, so it is reported as the wheel's button and the other 17
    /// keys as ExpressKeys, B first. Bytes 3-5 are the remote's serial number (not used). Byte 11 bits 6-7 are the remote's
    /// own mode light (read-only, three modes).
    /// <para/>Modified for Tablet App for Mac (Version 33, TASKS #259): not part of OpenTabletDriver 0.6.8-rc1. UNTESTED on a
    /// real remote: written from the open Linux and libwacom sources only.
    /// </summary>
    public struct ExpressKeyRemoteReport : IAuxReport, IWheelButtonReport, IAbsoluteWheelReport
    {
        /// <summary>The remote's key report id (WACOM_REPORT_REMOTE).</summary>
        public const byte ReportId = 17;

        /// <summary>The ring's highest position (72 positions, 0-71, as the Linux driver's ABS_WHEEL range).</summary>
        public const uint RingMax = 71;

        public ExpressKeyRemoteReport(byte[] report)
        {
            Raw = report;
            byte b9 = report[9], b10 = report[10], b11 = report[11], ring = report[12];

            WheelButtons = [[b9.IsBitSet(0)]];   // key A: the ring's centre button
            AuxButtons =
            [
                b9.IsBitSet(1), b9.IsBitSet(2), b9.IsBitSet(3), b9.IsBitSet(4), b9.IsBitSet(5), b9.IsBitSet(6), b9.IsBitSet(7),
                b10.IsBitSet(0), b10.IsBitSet(1), b10.IsBitSet(2), b10.IsBitSet(3), b10.IsBitSet(4), b10.IsBitSet(5), b10.IsBitSet(6), b10.IsBitSet(7),
                b11.IsBitSet(0), b11.IsBitSet(1),
            ];

            // Bit 7: a finger is on the ring. The position counts 1-72; 0 with bit 7 set can't be placed, so it reads as no touch.
            uint position = (uint)(ring & 0x7F);
            AnalogPositions = [ring.IsBitSet(7) && position >= 1 ? System.Math.Min(position - 1, RingMax) : null];
        }

        public byte[] Raw { set; get; }
        public bool[] AuxButtons { set; get; }
        public bool[][] WheelButtons { set; get; }
        public uint?[] AnalogPositions { get; set; }
    }
}
