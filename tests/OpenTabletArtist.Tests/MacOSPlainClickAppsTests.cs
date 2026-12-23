using OpenTabletDriver.Desktop.Interop.Input;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 47 hack (the owner, 23 Dec 2026: "can we hack this problem by telling the messages app that we use a mouse click when we
/// do a pen click?"): only Messages gets plain mouse clicks; drawing apps keep the pen's pressure and tilt.</summary>
public class MacOSPlainClickAppsTests
{
    [Fact]
    public void Messages_gets_plain_mouse_clicks()
    {
        Assert.True(MacOSPlainClickApps.Contains("com.apple.MobileSMS"));
        Assert.True(MacOSPlainClickApps.Contains("COM.APPLE.MOBILESMS"));
    }

    [Theory]
    [InlineData("com.adobe.Photoshop")]
    [InlineData("org.kde.krita")]
    [InlineData("com.celsys.clipstudiopaint")]
    [InlineData("com.apple.Safari")]
    [InlineData("")]
    [InlineData(null)]
    public void Other_apps_keep_the_pen_data(string? bundleId) => Assert.False(MacOSPlainClickApps.Contains(bundleId));
}
