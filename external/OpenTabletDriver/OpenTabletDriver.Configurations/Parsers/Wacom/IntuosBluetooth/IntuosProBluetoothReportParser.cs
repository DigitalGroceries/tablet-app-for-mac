using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using OpenTabletDriver.Configurations.Parsers.Wacom.IntuosV2;
using OpenTabletDriver.Plugin.Tablet;
using OpenTabletDriver.Plugin.Tablet.Wheel;

namespace OpenTabletDriver.Configurations.Parsers.Wacom.IntuosBluetooth
{
    /// <summary>
    /// Tablet App for Mac (Version 35, TASKS #339): Wacom Intuos Pro 2017 (PTH-460, PTH-660, PTH-860) over Bluetooth.
    /// Byte layout from the Linux Wacom driver (wacom_intuos_pro2_bt_pen and wacom_intuos_pro2_bt_pad, types
    /// INTUOSP2_BT / INTUOSP2S_BT): report 0x80/0x81, at least 286 bytes, 7 pen frames of 14 bytes from byte 1
    /// (flags, X, Y, pressure as LE16 at +1/+3/+5, tilt X/Y signed at +7/+8, rotation LE16 at +9, distance at +13),
    /// ExpressKeys in byte 282, the ring's centre button in byte 281 bit 6, the ring in byte 285 (bit 7 = touched).
    /// The ring counts the reversed way, as on USB, so it gets the same correction (IntuosV2ReversedRingReportParser).
    /// <para/>Modified for Tablet App for Mac: not part of OpenTabletDriver 0.6.8-rc1.
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public class IntuosProBluetoothReportParser : IReportParser<IDeviceReport>
    {
        public const int FrameLength = 14;
        public const int FrameCount = 7;
        public const int CentreByte = 281;
        public const int KeysByte = 282;
        public const int RingByte = 285;
        public const int MinLength = RingByte + 1;

        public virtual IDeviceReport Parse(byte[] data)
        {
            if (data.Length < MinLength || (data[0] != 0x80 && data[0] != 0x81))
                return new DeviceReport(data);

            // Every valid frame, oldest first, as IntuosBluetoothReportParser does (#120).
            var frames = new List<IDeviceReport>(FrameCount);
            for (int i = 0; i < FrameCount; i++)
            {
                int at = 1 + i * FrameLength;
                if ((data[at] & 0x80) == 0)
                    continue;

                // A valid frame without the proximity bit is the pen leaving (Linux: wacom_exit_report).
                if ((data[at] & 0x40) == 0)
                {
                    if (frames.Count == 0 || frames[^1] is not OutOfRangeReport)
                        frames.Add(new OutOfRangeReport(data));
                    continue;
                }

                frames.Add(new IntuosProBluetoothReport(data, at));
            }

            return frames.Count switch
            {
                0 => new IntuosProBluetoothAuxReport(data),
                1 => frames[0],
                _ => new MultiFrameReport(data, frames.ToArray())
            };
        }
    }

    /// <summary>The ExpressKeys, the ring and its centre button, sent in every Bluetooth report.</summary>
    public struct IntuosProBluetoothAuxReport : IAuxReport, IAbsoluteWheelReport, IWheelButtonReport
    {
        public IntuosProBluetoothAuxReport(byte[] report)
        {
            Raw = report;
            AuxButtons = ReadKeys(report);
            WheelButtons = [[report[IntuosProBluetoothReportParser.CentreByte].IsBitSet(6)]];
            AnalogPositions = ReadRing(report);
        }

        /// <summary>8 key bits (the PTH-460 uses the first 6, the PTH-660/860 all 8).</summary>
        public static bool[] ReadKeys(byte[] report)
        {
            var keys = report[IntuosProBluetoothReportParser.KeysByte];
            var result = new bool[8];
            for (int i = 0; i < 8; i++)
                result[i] = keys.IsBitSet(i);
            return result;
        }

        public static uint?[] ReadRing(byte[] report)
        {
            var ring = report[IntuosProBluetoothReportParser.RingByte];
            uint? raw = ring.IsBitSet(7) ? (uint)(ring & 0x7F) : null;
            return IntuosV2ReversedRingReportParser.Normalise([raw]);
        }

        public byte[] Raw { set; get; }
        public bool[] AuxButtons { set; get; }
        public bool[][] WheelButtons { set; get; }
        public uint?[] AnalogPositions { get; set; }
    }

    /// <summary>One pen frame; it also carries the keys, so a key pressed while the pen hovers is not lost.</summary>
    public struct IntuosProBluetoothReport : ITabletReport, IProximityReport, ITiltReport, IEraserReport, IRotationReport, IAuxReport
    {
        public IntuosProBluetoothReport(byte[] report, int frame)
        {
            Raw = report;
            var flags = report[frame];
            Position = new Vector2
            {
                X = Unsafe.ReadUnaligned<ushort>(ref report[frame + 1]),
                Y = Unsafe.ReadUnaligned<ushort>(ref report[frame + 3])
            };
            Pressure = Unsafe.ReadUnaligned<ushort>(ref report[frame + 5]);
            Tilt = new Vector2
            {
                X = (sbyte)report[frame + 7],
                Y = (sbyte)report[frame + 8]
            };
            Rotation = Unsafe.ReadUnaligned<short>(ref report[frame + 9]);
            Eraser = flags.IsBitSet(4);
            PenButtons =
            [
                flags.IsBitSet(1),
                flags.IsBitSet(2),
            ];
            NearProximity = flags.IsBitSet(5);
            HoverDistance = report[frame + 13];
            AuxButtons = IntuosProBluetoothAuxReport.ReadKeys(report);
        }

        public byte[] Raw { set; get; }
        public Vector2 Position { set; get; }
        public Vector2 Tilt { set; get; }
        public uint Pressure { set; get; }
        public bool Eraser { set; get; }
        public bool[] PenButtons { set; get; }
        public bool NearProximity { set; get; }
        public uint HoverDistance { set; get; }
        public int Rotation { set; get; }
        public bool[] AuxButtons { set; get; }
    }
}
