using System;
using System.Linq;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V32 (2 Dec 2026): the running-process scan runs on a timer thread. When the UI thread was already gone (the app quitting,
/// or a test session that ended), handing the result to it threw on that thread and took the whole process down (GitHub's macOS
/// runner, exit 134). Now the result is dropped and logged.</summary>
[Collection("DriverConflictPost")]
public class ConflictScanAfterUiGoneTests
{
    [Fact]
    public void AScanFromAnotherThread_WhenTheUiThreadIsGone_DoesNotThrow()
    {
        var old = DriverConflictMonitor.PostToUi;
        DriverConflictMonitor.PostToUi = _ => throw new NullReferenceException("dispatcher gone");
        try
        {
            using var monitor = new DriverConflictMonitor(processNames: () => new[] { "WacomTabletDriver" }.AsEnumerable());
            Exception? seen = null;
            var t = new System.Threading.Thread(() => { try { monitor.ScanProcesses(); } catch (Exception ex) { seen = ex; } });
            t.Start(); t.Join();
            Assert.Null(seen);
        }
        finally { DriverConflictMonitor.PostToUi = old; }
    }
}
