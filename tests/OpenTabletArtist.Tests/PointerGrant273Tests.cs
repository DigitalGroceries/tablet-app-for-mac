using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>#143, V36 item 26: macOS 27.3 System &amp; App Protection Override can limit the app to chosen apps.</summary>
public class PointerGrant273Tests
{
    [Theory]
    [InlineData(26, 9, false)]
    [InlineData(27, 0, false)]
    [InlineData(27, 2, false)]
    [InlineData(27, 3, true)]
    [InlineData(27, 4, true)]
    [InlineData(28, 0, true)]
    public void OverridePage_From27Point3(int major, int minor, bool expected) =>
        Assert.Equal(expected, MacAccessibility.IsOverridePage(major, minor));

    [Theory]
    [InlineData(15, 0, "Accessibility")]
    [InlineData(27, 0, "Device Control and Data Access")]
    [InlineData(27, 2, "Device Control and Data Access")]
    [InlineData(27, 3, "System & App Protection Override")]
    [InlineData(28, 0, "System & App Protection Override")]
    public void PaneName_FollowsTheMacVersion(int major, int minor, string expected) =>
        Assert.Equal(expected, MacAccessibility.PointerPaneName(major, minor));

    [Fact]
    public void Classify_BeforeAndFrom27Point3()
    {
        // Before 27.3: being trusted is enough, whatever the posting answer.
        Assert.Equal(PointerGrant.Full, MacAccessibility.Classify(trusted: true, canPost: false, overridePage: false));
        Assert.Equal(PointerGrant.Missing, MacAccessibility.Classify(false, true, false));
        // 27.3: trusted without posting = limited to chosen apps (#143).
        Assert.Equal(PointerGrant.ChosenAppsOnly, MacAccessibility.Classify(true, false, true));
        Assert.Equal(PointerGrant.Full, MacAccessibility.Classify(true, true, true));
        Assert.Equal(PointerGrant.Missing, MacAccessibility.Classify(false, false, true));
        Assert.Equal(PointerGrant.Missing, MacAccessibility.Classify(false, true, true));
    }

    [Fact]
    public void PermissionBits_Decode()
    {
        Assert.Null(MacAccessibility.DecodePermissionBits(0));     // a crash or a kill is not an answer
        Assert.Null(MacAccessibility.DecodePermissionBits(1));
        Assert.Null(MacAccessibility.DecodePermissionBits(134));
        Assert.Equal((false, false, false), MacAccessibility.DecodePermissionBits(8));
        Assert.Equal((true, true, true), MacAccessibility.DecodePermissionBits(15));
        Assert.Equal((false, true, true), MacAccessibility.DecodePermissionBits(8 | 2 | 4));
    }

    [Fact]
    public void DiagnosticLine_NamesTheState()
    {
        var limited = SystemInputReport.FormatPointerGrant(PointerGrant.ChosenAppsOnly, 27, 3, fresh: true);
        Assert.Contains("Pointer control (System & App Protection Override, macOS 27.3): ONLY CHOSEN APPS", limited);
        Assert.Contains("Override System Protections", limited);
        Assert.DoesNotContain("restart", limited);
        Assert.Contains("allowed for all apps", SystemInputReport.FormatPointerGrant(PointerGrant.Full, 27, 3, true));
        Assert.Contains("NOT allowed", SystemInputReport.FormatPointerGrant(PointerGrant.Missing, 27, 2, true));
        Assert.Contains("Device Control and Data Access, macOS 27.2", SystemInputReport.FormatPointerGrant(PointerGrant.Missing, 27, 2, true));
        Assert.Contains("a newer grant shows after a restart", SystemInputReport.FormatPointerGrant(PointerGrant.Full, 27, 3, fresh: false));
    }
}
