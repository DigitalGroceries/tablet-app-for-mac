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
}
