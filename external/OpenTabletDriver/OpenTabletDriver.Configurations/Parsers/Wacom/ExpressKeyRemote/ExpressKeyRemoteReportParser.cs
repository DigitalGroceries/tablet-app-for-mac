using System.Diagnostics.CodeAnalysis;
using OpenTabletDriver.Plugin.Tablet;

namespace OpenTabletDriver.Configurations.Parsers.Wacom.ExpressKeyRemote
{
    /// <summary>
    /// The Wacom ExpressKey Remote's receiver, used as a tablet's auxiliary device: its key reports (id 17) become
    /// <see cref="ExpressKeyRemoteReport"/>; anything else (the pairing list, id 16, and any report not yet known) is passed on
    /// as a plain <see cref="DeviceReport"/>, so it shows, raw, in the app's "Record the problem" recording.
    /// <para/>Modified for Tablet App for Mac (Version 33, TASKS #259): not part of OpenTabletDriver 0.6.8-rc1.
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public class ExpressKeyRemoteReportParser : IReportParser<IDeviceReport>
    {
        public IDeviceReport Parse(byte[] report) =>
            report.Length >= 13 && report[0] == ExpressKeyRemoteReport.ReportId
                ? new ExpressKeyRemoteReport(report)
                : new DeviceReport(report);
    }
}
