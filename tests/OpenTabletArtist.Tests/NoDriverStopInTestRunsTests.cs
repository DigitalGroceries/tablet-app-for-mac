using System.Diagnostics;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>24 Dec 2026: the owner's real tablet driver got SIGTERM twice while the screen-test suite ran (08:55 and 09:32),
/// so his pen stopped. A test run never stops the owner's driver or any program in /Applications.</summary>
public class NoDriverStopInTestRunsTests
{
    [Theory]
    [InlineData("/Applications/Tablet App for Mac.app/Contents/MacOS/Daemon/arm64/OpenTabletDriver.Daemon", true)]
    [InlineData("/Applications/Safari.app/Contents/MacOS/Safari", true)]
    [InlineData("/tmp/ota-tests/x/OpenTabletDriver.Daemon", true)]
    [InlineData(null, true)]
    [InlineData("/bin/sleep", false)]
    public void Drivers_and_installed_apps_are_off_limits(string? path, bool isProtected) =>
        Assert.Equal(isProtected, TestRunProcessGuard.IsProtectedPath(path));

    [Fact]
    public void A_test_run_leaves_the_owners_programs_alone()
    {
        Assert.True(ScreenMasks.IsTestRun());
        Assert.False(TestRunProcessGuard.RefuseInTestRun(System.Environment.ProcessId));   // itself: not refused, never signalled anyway
        Assert.Equal(0, StaleDriverGuard.StopIfStale());
    }

    [Fact]
    public void The_stop_paths_refuse_an_installed_driver()
    {
        // A pid whose path can't be read counts as protected: the stop paths must refuse it without signalling.
        const int noSuchPid = int.MaxValue - 7;
        Assert.True(TestRunProcessGuard.RefuseInTestRun(noSuchPid));
        Assert.Contains(noSuchPid, TestRunProcessGuard.Refused);
    }
}
