using System.Linq;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

public class DisplayMappingApplierTests
{
    private const int Precision = 3;

    private static Profile ProfileWithAbsolute(string tablet = "Test Tablet") =>
        new()
        { OutputMode = new OpenTabletDriver.Desktop.Reflection.PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)),
            Tablet = tablet,
            AbsoluteModeSettings = new AbsoluteModeSettings
            {
                Display = new AreaSettings(),
                Tablet = new AreaSettings(),
            },
        };

    private static DisplayInfo Display(int number, int x, int y, int w, int h, bool primary = false) =>
        new(number, $"Monitor {number}", w, h, x, y, primary);

    // A standard extended layout: primary at the desktop origin, a second monitor to its right.
    private static DisplayInfo[] TwoMonitors() => new[]
    {
        Display(1, 0, 0, 1920, 1080, primary: true),
        Display(2, 1920, 0, 2560, 1440),
    };

    [Fact]
    public void ApplyToProfile_SetsDisplayAreaToWholeMonitor_Centered()
    {
        var displays = TwoMonitors();
        var p = ProfileWithAbsolute();
        var ok = DisplayMappingApplier.ApplyToProfile(p, (152f, 95f), displays[1], displays);

        Assert.True(ok);
        var disp = p.AbsoluteModeSettings.Display;
        Assert.Equal(2560f, disp.Width, Precision);
        Assert.Equal(1440f, disp.Height, Precision);
        // Primary at the origin ⇒ virtual-screen space equals raw coords: monitor centre.
        Assert.Equal(1920f + 2560f / 2f, disp.X, Precision);
        Assert.Equal(0f + 1440f / 2f, disp.Y, Precision);
    }

    // Regression for the duplicated-display bug: the primary (2) is at x=0 with another monitor (1) to
    // its LEFT at x=-2880 (a layout duplication can produce). The stored area must be in OTD's 0-based
    // virtual-desktop space (origin at the desktop's min corner) so it lands on monitor 2 — not the raw
    // monitor centre, which sat inside monitor 1 (the left-shift the user reported).
    [Fact]
    public void ApplyToProfile_PrimaryNotTopLeft_PlacesAreaInZeroBasedDesktopSpace()
    {
        var displays = new[]
        {
            Display(1, -2880, 0, 2880, 1800),            // left of the primary
            Display(2, 0, 0, 1920, 1080, primary: true), // primary at x=0
        };
        var p = ProfileWithAbsolute();
        DisplayMappingApplier.ApplyToProfile(p, (152f, 95f), displays[1], displays);

        var disp = p.AbsoluteModeSettings.Display;
        // minX=-2880 ⇒ X = display.X - minX + width/2 = 0 - (-2880) + 1920/2 = 3840 (centre of monitor 2,
        // whose 0-based span is 2880..4800). Monitor 1 occupies 0..2880.
        Assert.Equal(3840f, disp.X, Precision);
        Assert.Equal(540f, disp.Y, Precision);
        Assert.NotEqual(960f, disp.X, Precision);        // the old raw-centre value — sat inside monitor 1
        // And it still round-trips through CurrentlyMapped.
        Assert.Equal(2, DisplayMappingApplier.CurrentlyMapped(p, displays)!.Number);
    }

    [Fact]
    public void ApplyToProfile_FitsTabletAreaToDisplayAspect_AspectLocked()
    {
        var p = ProfileWithAbsolute();
        var d = Display(1, 0, 0, 1920, 1080, primary: true);
        DisplayMappingApplier.ApplyToProfile(p, (152f, 95f), d, new[] { d });

        var tab = p.AbsoluteModeSettings.Tablet;
        // 16:9 display wider than the 152x95 tablet → full width, reduced height, centered.
        Assert.Equal(152f, tab.Width, Precision);
        Assert.Equal(152f * 1080f / 1920f, tab.Height, Precision);
        Assert.Equal(76f, tab.X, Precision);
        Assert.Equal(47.5f, tab.Y, Precision);
        Assert.True(p.AbsoluteModeSettings.LockAspectRatio);
    }

    [Fact]
    public void ApplyToProfile_FallsBackToProfileTabletSize_WhenNoDigitizer()
    {
        var p = ProfileWithAbsolute();
        p.AbsoluteModeSettings.Tablet.Width = 100f;
        p.AbsoluteModeSettings.Tablet.Height = 100f;

        var d = Display(1, 0, 0, 1000, 500, primary: true);
        var ok = DisplayMappingApplier.ApplyToProfile(p, digitizer: null, d, new[] { d });

        Assert.True(ok);
        // 2:1 display vs 1:1 fallback tablet → full width 100, half height.
        Assert.Equal(100f, p.AbsoluteModeSettings.Tablet.Width, Precision);
        Assert.Equal(50f, p.AbsoluteModeSettings.Tablet.Height, Precision);
    }

    [Fact]
    public void ApplyToProfile_ReturnsFalse_WhenNoAbsoluteSettings()
    {
        var p = new Profile { OutputMode = new OpenTabletDriver.Desktop.Reflection.PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)), Tablet = "X", AbsoluteModeSettings = null! };
        var d = Display(1, 0, 0, 1920, 1080, primary: true);
        Assert.False(DisplayMappingApplier.ApplyToProfile(p, (152f, 95f), d, new[] { d }));
    }

    [Fact]
    public void CurrentlyMapped_RoundTripsApply()
    {
        var displays = new[]
        {
            Display(1, 0, 0, 1920, 1080, primary: true),
            Display(2, 1920, 0, 2560, 1440),
        };
        var p = ProfileWithAbsolute();
        DisplayMappingApplier.ApplyToProfile(p, (152f, 95f), displays[1], displays);

        var mapped = DisplayMappingApplier.CurrentlyMapped(p, displays);
        Assert.NotNull(mapped);
        Assert.Equal(2, mapped!.Number);
    }

    [Fact]
    public void CurrentlyMapped_NullWhenNotAFullMonitorMatch()
    {
        var displays = new[] { Display(1, 0, 0, 1920, 1080) };
        var p = ProfileWithAbsolute();
        // A sub-area, not a whole monitor.
        p.AbsoluteModeSettings.Display.Width = 800;
        p.AbsoluteModeSettings.Display.Height = 600;
        p.AbsoluteModeSettings.Display.X = 400;
        p.AbsoluteModeSettings.Display.Y = 300;

        Assert.Null(DisplayMappingApplier.CurrentlyMapped(p, displays));
    }

    [Fact]
    public void ClassifyMapping_Clean_ForWholeMonitorMapping()
    {
        var displays = TwoMonitors();
        var p = ProfileWithAbsolute();
        DisplayMappingApplier.ApplyToProfile(p, (152f, 95f), displays[1], displays);
        Assert.Equal(DisplayMappingValidity.Clean, DisplayMappingApplier.ClassifyMapping(p, displays));
    }

    [Fact]
    public void ClassifyMapping_Custom_ForOnScreenSubRegion()
    {
        var displays = new[] { Display(1, 0, 0, 1920, 1080, primary: true) };
        var p = ProfileWithAbsolute();
        var d = p.AbsoluteModeSettings.Display;
        d.Width = 800; d.Height = 600; d.X = 400; d.Y = 300; // fully inside the monitor, but not the whole one
        Assert.Equal(DisplayMappingValidity.Custom, DisplayMappingApplier.ClassifyMapping(p, displays));
    }

    [Fact]
    public void ClassifyMapping_OffScreen_WhenAreaExtendsBeyondDisplays()
    {
        var displays = new[] { Display(1, 0, 0, 1920, 1080, primary: true) };
        var p = ProfileWithAbsolute();
        var d = p.AbsoluteModeSettings.Display;
        // A large area centred so it spills well past the monitor's right and bottom edges.
        d.Width = 2560; d.Height = 1440; d.X = 1500; d.Y = 800;
        Assert.Equal(DisplayMappingValidity.OffScreen, DisplayMappingApplier.ClassifyMapping(p, displays));
    }

    [Fact]
    public void ClassifyMapping_None_ForDegenerateAreaOrNoDisplays()
    {
        var displays = new[] { Display(1, 0, 0, 1920, 1080, primary: true) };
        Assert.Equal(DisplayMappingValidity.None,
            DisplayMappingApplier.ClassifyMapping(ProfileWithAbsolute(), displays)); // default area is zero-size

        var mapped = ProfileWithAbsolute();
        DisplayMappingApplier.ApplyToProfile(mapped, (152f, 95f), displays[0], displays);
        Assert.Equal(DisplayMappingValidity.None,
            DisplayMappingApplier.ClassifyMapping(mapped, System.Array.Empty<DisplayInfo>()));
    }

    // Regression for the "Calibration unavailable" bug: with a monitor at a NEGATIVE virtual-desktop
    // coordinate (e.g. a display left of the primary — 3-monitor layouts, and seen on macOS), the desktop
    // origin isn't (0,0). ApplyToProfile stores the area in min-shifted 0-based coords, and CurrentlyMapped
    // must match it back through the same shift. (An earlier ad-hoc matcher compared the stored centre to raw
    // display coordinates and failed here, wrongly reporting no mapped display.) (#140)
    [Fact]
    public void CurrentlyMapped_MatchesThroughNegativeCoordinateOrigin()
    {
        var displays = new[]
        {
            Display(1, 0, 0, 1920, 1080, primary: true),  // primary
            Display(2, 0, 1080, 960, 540),                // secondary below (the target)
            Display(3, -1920, 0, 1920, 1080),             // a monitor to the LEFT → minX = -1920
        };
        var p = ProfileWithAbsolute();

        DisplayMappingApplier.ApplyToProfile(p, (297.76f, 169.24f), displays[1], displays); // map to #2

        // Stored centre is in 0-based coords ((0 - -1920) + 480 = 2400), not the raw 480 — CurrentlyMapped
        // must still resolve it to display #2.
        var mapped = DisplayMappingApplier.CurrentlyMapped(p, displays);
        Assert.NotNull(mapped);
        Assert.Equal(2, mapped!.Number);
        Assert.Equal(2400f, p.AbsoluteModeSettings.Display.X, Precision); // documents the 0-based centre
    }

    // --- Desktop origin (OTD's 0-based space → screen coordinates) ---

    // A big monitor LEFT of the primary, so the desktop's top-left sits at a negative X.
    private static DisplayInfo[] MonitorLeftOfPrimary() => new[]
    {
        Display(1, 0, 0, 1920, 1080, primary: true),
        Display(2, -2880, 0, 2880, 1800),
    };

    [Fact]
    public void DesktopOrigin_IsTheTopLeftMostMonitorCorner()
        => Assert.Equal(new System.Numerics.Vector2(-2880, 0), DisplayMappingApplier.DesktopOrigin(MonitorLeftOfPrimary()));

    [Fact]
    public void DesktopOrigin_IsZero_WhenPrimaryIsTopLeft()
    {
        Assert.Equal(System.Numerics.Vector2.Zero, DisplayMappingApplier.DesktopOrigin(TwoMonitors()));
        Assert.Equal(System.Numerics.Vector2.Zero, DisplayMappingApplier.DesktopOrigin(System.Array.Empty<DisplayInfo>()));
    }

    [Fact]
    public void MappedCenterPlusOrigin_IsTheMonitorsScreenCentre()
    {
        // The pen at the middle of a primary-mapped tablet lands on the primary's screen centre (960, 540),
        // not 2880 px to its right where the 0-based coordinate alone would put it.
        var displays = MonitorLeftOfPrimary();
        var (cx, cy) = DisplayMappingApplier.MappedCenter(displays[0], displays);
        var screen = new System.Numerics.Vector2(cx, cy) + DisplayMappingApplier.DesktopOrigin(displays);

        Assert.Equal(960f, screen.X, Precision);
        Assert.Equal(540f, screen.Y, Precision);
    }

    // ── All displays (the whole extended desktop, Wacom's "Full") ──────────────

    // An uneven three-screen layout (a laptop, a large TV above-right, a monitor to the left) — made-up
    // positions, not anyone's real desk.
    private static DisplayInfo[] ThreeUneven() => new[]
    {
        Display(1, 0, 0, 1496, 967, primary: true),
        Display(2, 337, -1923, 3360, 1890),
        Display(3, -1600, -500, 1600, 1000),
    };

    [Fact]
    public void AllDisplaysArea_IsTheBoundingBoxOfEveryMonitor_CentrePositioned()
    {
        var a = DisplayMappingApplier.AllDisplaysArea(ThreeUneven())!.Value;
        Assert.Equal(1600 + 337 + 3360, a.Width, Precision);   // from x=-1600 to x=337+3360
        Assert.Equal(1923 + 967, a.Height, Precision);         // from y=-1923 to y=967
        Assert.Equal(a.Width / 2, a.X, Precision);
        Assert.Equal(a.Height / 2, a.Y, Precision);
    }

    [Fact]
    public void ApplyAllDisplays_SpansTheDesktop_WithTheFullTabletUnlocked()
    {
        var p = ProfileWithAbsolute();
        Assert.True(DisplayMappingApplier.ApplyAllDisplays(p, (157.48f, 98.425f), ThreeUneven(), forceProportions: false));
        var abs = p.AbsoluteModeSettings!;
        Assert.Equal(157.48f, abs.Tablet.Width, Precision);
        Assert.Equal(98.425f, abs.Tablet.Height, Precision);
        Assert.Equal(157.48f / 2, abs.Tablet.X, Precision);
        Assert.False(abs.LockAspectRatio);
        Assert.True(DisplayMappingApplier.IsAllDisplays(p, ThreeUneven()));
        Assert.Null(DisplayMappingApplier.CurrentlyMapped(p, ThreeUneven()));
        Assert.Equal(DisplayMappingValidity.Clean, DisplayMappingApplier.ClassifyMapping(p, ThreeUneven()));
    }

    /// <summary>V34, GitHub #140 (Pat-wik; reproduced on Digital Groceries' PTK-440, 8 Dec 2026): with All displays and
    /// Force Proportions off, a re-plug or a long Mac sleep fits the area again, and that set the rotation back to 0, so a
    /// left-handed 180° setup was lost. The rotation stays; at 90°/270° the whole tablet is used with the sides swapped.</summary>
    [Theory]
    [InlineData(180f)]
    [InlineData(90f)]
    [InlineData(270f)]
    public void ApplyAllDisplays_WithoutProportions_KeepsTheRotation(float rotation)
    {
        var p = ProfileWithAbsolute();
        var abs = p.AbsoluteModeSettings!;
        abs.Tablet.Rotation = rotation;
        Assert.True(DisplayMappingApplier.ApplyAllDisplays(p, (157.48f, 98.425f), ThreeUneven(), forceProportions: false));
        Assert.Equal(rotation, abs.Tablet.Rotation, Precision);
        bool turned = rotation % 180 != 0;
        Assert.Equal(turned ? 98.425f : 157.48f, abs.Tablet.Width, Precision);
        Assert.Equal(turned ? 157.48f : 98.425f, abs.Tablet.Height, Precision);
        Assert.Equal(157.48f / 2, abs.Tablet.X, Precision);
        Assert.Equal(98.425f / 2, abs.Tablet.Y, Precision);
        // Once fitted, it is not "stale" again (no apply/save loop on the next reconnect).
        Assert.False(DisplayMappingApplier.NeedsAllDisplaysFit(p, (157.48f, 98.425f), ThreeUneven(), forceProportions: false));
    }

    [Fact]
    public void ApplyAllDisplays_WithoutTheTabletSize_SetsTheDesktop_AndLeavesTheTabletAreaAlone()
    {
        // Seen on a Mac (20 Oct): All displays chosen before the tablet was detected used the stored
        // 113x64 area as if it were the whole tablet and moved it into the top-left corner.
        var p = ProfileWithAbsolute();
        var abs = p.AbsoluteModeSettings!;
        abs.Tablet.Width = 113.3f; abs.Tablet.Height = 63.7f; abs.Tablet.X = 78.74f; abs.Tablet.Y = 49.2f;

        Assert.True(DisplayMappingApplier.ApplyAllDisplays(p, null, ThreeUneven(), forceProportions: false));

        Assert.True(DisplayMappingApplier.IsAllDisplays(p, ThreeUneven()));
        Assert.Equal(113.3f, abs.Tablet.Width, Precision);
        Assert.Equal(63.7f, abs.Tablet.Height, Precision);
        Assert.Equal(78.74f, abs.Tablet.X, Precision);
        Assert.Equal(49.2f, abs.Tablet.Y, Precision);
    }

    [Fact]
    public void HealthCollector_TreatsTheWholeDesktopAsClean_NotOffScreen()
    {
        var p = ProfileWithAbsolute();
        var displays = ThreeUneven();
        DisplayMappingApplier.ApplyAllDisplays(p, (157.48f, 98.425f), displays);
        var bounds = displays.Select(d => new OtdHealth.Collector.DisplayBounds(d.X, d.Y, d.Width, d.Height)).ToArray();
        Assert.Equal(OtdHealth.DisplayMappingStatus.Clean, OtdHealth.Collector.ProfileInspector.ClassifyMapping(p, bounds));
    }

    [Fact]
    public void IsAllDisplays_FalseForASingleMonitorMapping()
    {
        var p = ProfileWithAbsolute();
        var displays = ThreeUneven();
        DisplayMappingApplier.ApplyToProfile(p, (157.48f, 98.425f), displays[0], displays);
        Assert.False(DisplayMappingApplier.IsAllDisplays(p, displays));
    }

    [Fact]
    public void ApplyAllDisplays_ForceProportions_KeepsTheDesktopShape()
    {
        var p = ProfileWithAbsolute();
        var displays = ThreeUneven();
        Assert.True(DisplayMappingApplier.ApplyAllDisplays(p, (157.48f, 98.425f), displays));
        var abs = p.AbsoluteModeSettings!;
        var all = DisplayMappingApplier.AllDisplaysArea(displays)!.Value;
        Assert.Equal(all.Width / all.Height, abs.Tablet.Width / abs.Tablet.Height, 2);
        Assert.True(abs.Tablet.Width <= 157.48f + 0.01f && abs.Tablet.Height <= 98.425f + 0.01f);
        Assert.True(abs.LockAspectRatio);
        Assert.True(DisplayMappingApplier.IsAllDisplays(p, displays));
    }

    // ── Build F: All displays chosen before the tablet was detected gets fitted once its size is known ──

    // Two monitors whose bounding box is 3697 x 2890, the whole desktop on the user's Mac (20 Oct).
    private static DisplayInfo[] TestDesktop() => new[]
    {
        Display(1, 0, 0, 1496, 967, primary: true),
        Display(2, 337, -1923, 3360, 1890),
    };

    [Fact]
    public void TestDesktop_IsTheBoundingBoxSeenOnTheMac()
    {
        var a = DisplayMappingApplier.AllDisplaysArea(TestDesktop())!.Value;
        Assert.Equal(3697f, a.Width, Precision);
        Assert.Equal(2890f, a.Height, Precision);
    }

    [Fact]
    public void NeedsAllDisplaysFit_AfterChoosingAllDisplaysWithoutTheTabletSize()
    {
        var p = ProfileWithAbsolute();
        var abs = p.AbsoluteModeSettings!;
        abs.Tablet.Width = 113.3f; abs.Tablet.Height = 63.7f; abs.Tablet.X = 56.66f; abs.Tablet.Y = 31.87f;
        DisplayMappingApplier.ApplyAllDisplays(p, null, TestDesktop());

        Assert.False(DisplayMappingApplier.NeedsAllDisplaysFit(p, null, TestDesktop()));            // size still unknown
        Assert.True(DisplayMappingApplier.NeedsAllDisplaysFit(p, (157.48f, 98.425f), TestDesktop())); // now known: stale

        // Fitting it gives the user's working area (125.9 x 98.4 mm) and then nothing more is needed.
        DisplayMappingApplier.ApplyAllDisplays(p, (157.48f, 98.425f), TestDesktop());
        Assert.Equal(125.9f, abs.Tablet.Width, 1);
        Assert.Equal(98.4f, abs.Tablet.Height, 1);
        Assert.Equal(157.48f / 2, abs.Tablet.X, Precision);
        Assert.Equal(98.425f / 2, abs.Tablet.Y, Precision);
        Assert.False(DisplayMappingApplier.NeedsAllDisplaysFit(p, (157.48f, 98.425f), TestDesktop()));
    }

    [Fact]
    public void NeedsAllDisplaysFit_FollowsTheForceProportionsChoice()
    {
        var p = ProfileWithAbsolute();
        DisplayMappingApplier.ApplyAllDisplays(p, (157.48f, 98.425f), TestDesktop(), forceProportions: false);
        Assert.False(DisplayMappingApplier.NeedsAllDisplaysFit(p, (157.48f, 98.425f), TestDesktop(), forceProportions: false));
        Assert.True(DisplayMappingApplier.NeedsAllDisplaysFit(p, (157.48f, 98.425f), TestDesktop(), forceProportions: true));
    }

    [Fact]
    public void NeedsAllDisplaysFit_FalseForASingleMonitorMapping()
    {
        var p = ProfileWithAbsolute();
        var displays = TestDesktop();
        DisplayMappingApplier.ApplyToProfile(p, (157.48f, 98.425f), displays[0], displays);
        Assert.False(DisplayMappingApplier.NeedsAllDisplaysFit(p, (157.48f, 98.425f), displays));
    }
}
