using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>The owner, 24 Dec 2026: "You have just now opened my mac system settings / device control and data access. Find why you didi it
/// and stop it." The screen tests press the app's "Open settings" buttons; in a test run nothing may ever open on the owner's Mac.</summary>
public class NoSettingsInTestRunsTests
{
    [Fact]
    public void Opening_settings_in_a_test_run_only_records_the_request()
    {
        Assert.True(ScreenMasks.IsTestRun());
        int before = PlatformShell.TestRunOpenRequests.Count;
        PlatformShell.OpenAccessibilitySettings();
        PlatformShell.OpenInputMonitoringSettings();
        PlatformShell.OpenDisplaySettings();
        Assert.True(PlatformShell.TestRunOpenRequests.Count >= before + (System.OperatingSystem.IsMacOS() ? 3 : 0));
    }

    /// <summary>The fresh permission check starts a second copy of the app; in a test run that copy would be the test host
    /// ("unknown option: --check-permissions", 12 times in the 24 Dec sweep run). A test run starts no other program.</summary>
    [Fact]
    public void The_fresh_permission_check_starts_no_program_in_a_test_run()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var (_, fresh) = MacAccessibility.FreshPointerGrant();
        Assert.False(fresh);
        Assert.True(clock.ElapsedMilliseconds < 1000, $"took {clock.ElapsedMilliseconds} ms - did it start a program?");
    }
}
