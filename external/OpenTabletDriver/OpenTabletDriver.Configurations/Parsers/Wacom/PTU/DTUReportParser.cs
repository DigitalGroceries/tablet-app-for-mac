using System.Diagnostics.CodeAnalysis;
using OpenTabletDriver.Plugin.Tablet;

namespace OpenTabletDriver.Configurations.Parsers.Wacom.PTU
{
    /// <summary>
    /// Parser for Wacom DTU signature displays (DTU-1631, DTU-2231) following Linux
    /// drivers/hid/wacom_wac.c (wacom_dtu_irq): same 8-byte layout as PTU, except pressure
    /// is 9 bits (((data[7] &amp; 0x01) &lt;&lt; 8) | data[6]) and eraser is data[1] &amp; 0x0c.
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public class DTUReportParser : IReportParser<IDeviceReport>
    {
        public virtual IDeviceReport Parse(byte[] report)
        {
            var parsed = new PTUTabletReport(report);
            parsed.Pressure = (uint)(((report[7] & 0x01) << 8) | report[6]);
            parsed.Eraser = (report[1] & 0x0C) != 0;
            return parsed;
        }
    }
}
