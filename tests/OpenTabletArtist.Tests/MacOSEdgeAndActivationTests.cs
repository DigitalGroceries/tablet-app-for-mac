using System.Collections.Generic;
using System.Numerics;
using OpenTabletDriver.Desktop.Interop.Input;
using Xunit;
using Rect = OpenTabletDriver.Desktop.Interop.Input.MacOSScreenEdge.Rect;
using W = OpenTabletDriver.Desktop.Interop.Input.MacOSWindowPick.Window;

namespace OpenTabletArtist.Tests;

/// <summary>Version 25, second report (PTH-850, macOS 27): the Dock edge clamp (OTD #4726) and the rules for
/// choosing which app to activate under a pen tap.</summary>
public class MacOSEdgeAndActivationTests
{
    static readonly Rect Main = new(Vector2.Zero, new Vector2(1512, 982));
    static readonly Rect Right = new(new Vector2(1512, -200), new Vector2(2560, 1440));
    static readonly Rect Virtual = new(new Vector2(0, -200), new Vector2(4072, 1440));
    const float I = MacOSScreenEdge.Inset;

    [Fact]
    public void Bottom_and_right_edges_are_pulled_in_by_one_64th()
    {
        var p = MacOSScreenEdge.Clamp(new Vector2(1512, 982), new[] { Main }, Main);
        Assert.Equal(1512 - I, p.X);
        Assert.Equal(982 - I, p.Y);
        Assert.True(p.Y > 981.9f);   // still at the edge, so the Dock triggers
    }

    [Fact]
    public void APointInsideAMask_LeavesByTheNearestEdge()
    {
        var mask = new Rect(Vector2.Zero, new Vector2(100, 40));
        var outTop = MacOSScreenEdge.Exclude(new Vector2(50, 10), new[] { mask });
        Assert.True(outTop.Y < 0);
        Assert.Equal(50, outTop.X);
        var outLeft = MacOSScreenEdge.Exclude(new Vector2(5, 20), new[] { mask });
        Assert.True(outLeft.X < 0);
        Assert.Equal(new Vector2(150, 10), MacOSScreenEdge.Exclude(new Vector2(150, 10), new[] { mask }));
    }

    [Fact]
    public void A_corner_mask_pushes_the_pen_inward_never_off_the_screen()
    {
        // 3a7 test, 19 Dec 2026: corner patches let the pen into the corner (it was pushed off-screen, then clamped back)
        var corner = new Rect(Vector2.Zero, new Vector2(120, 120));
        var p = MacOSScreenEdge.Exclude(new Vector2(3, 2), new[] { corner }, new[] { Main });
        Assert.True(p.X >= 120 || p.Y >= 120);
        Assert.True(p.X >= 0 && p.Y >= 0);
        var br = new Rect(new Vector2(1392, 862), new Vector2(120, 120));
        var q = MacOSScreenEdge.Exclude(new Vector2(1511, 981), new[] { br }, new[] { Main });
        Assert.True(q.X < 1392 || q.Y < 862);
        Assert.True(q.X < 1512 && q.Y < 982);
    }

    /// <summary>Digital Groceries' 3a8 test (19 Dec 2026, diagnostic 2026-12-19-1914): Sony above the Mac, a third screen to its right, a patch on
    /// each of the four corners as the app saved them. No screen corner inside a patch can be reached; the boxes are read unshifted.</summary>
    [Fact]
    public void The_owners_three_screens_and_four_corner_patches_keep_the_pen_out_of_every_corner()
    {
        var displays = new[]
        {
            new Rect(new Vector2(0, 0), new Vector2(1728, 1117)),         // main, built-in
            new Rect(new Vector2(152, -2160), new Vector2(3840, 2160)),   // Sony, above
            new Rect(new Vector2(1728, 0), new Vector2(1600, 1000)),      // third screen, right of the main one
        };
        var desktop = new Rect(new Vector2(0, -2160), new Vector2(3992, 3277));
        var masks = OpenTabletDriver.Desktop.Interop.Input.Absolute.MacOSAbsolutePointer.MasksFromFile(
            "0 -2160 819.25 819.25\n3172.75 -2160 819.25 819.25\n0 297.75 819.25 819.25\n3172.75 297.75 819.25 819.25\n");
        Assert.Equal(new Vector2(0, -2160), masks[0].Position);   // as the app wrote it, not shifted by the main screen's offset

        bool InMask(Vector2 p)
        {
            foreach (var m in masks)
                if (p.X >= m.Position.X && p.X < m.Position.X + m.Size.X && p.Y >= m.Position.Y && p.Y < m.Position.Y + m.Size.Y) return true;
            return false;
        }
        var pens = new[]
        {
            new Vector2(0, -2160), new Vector2(3992, -2160), new Vector2(0, 1117), new Vector2(3992, 1117),   // the tablet's corners
            new Vector2(152, -2160), new Vector2(3991.9f, -2160), new Vector2(0, 1116.9f), new Vector2(3327.9f, 999.9f),
            new Vector2(1, 1110), new Vector2(3320, 990),
        };
        foreach (var pen in pens)
        {
            var p = MacOSScreenEdge.Clamp(pen, displays, desktop);
            p = MacOSScreenEdge.SnapToOuterEdge(p, displays);
            p = MacOSScreenEdge.Exclude(p, masks, displays);
            Assert.False(InMask(p), $"pen {pen} ended at {p}, inside a patch");
            Assert.Contains(displays, d => p.X >= d.Position.X && p.X < d.Position.X + d.Size.X && p.Y >= d.Position.Y && p.Y < d.Position.Y + d.Size.Y);
        }
    }

    /// <summary>Digital Groceries' 3a9 test (19 Dec 2026, diagnostic 2026-12-19-2056): the top-right patch sat 7 px under the Sony's top and the pen
    /// slid along that strip into the corner. A patch side that close to a screen side is stretched to it.</summary>
    [Fact]
    public void A_patch_a_few_pixels_from_the_screen_edge_still_closes_the_corner()
    {
        var displays = new[]
        {
            new Rect(new Vector2(0, 0), new Vector2(1728, 1117)),
            new Rect(new Vector2(152, -2160), new Vector2(3840, 2160)),
            new Rect(new Vector2(1728, 0), new Vector2(1600, 1000)),
        };
        var desktop = new Rect(new Vector2(0, -2160), new Vector2(3992, 3277));
        var masks = MacOSScreenEdge.SnapMasksToScreenEdges(
            OpenTabletDriver.Desktop.Interop.Input.Absolute.MacOSAbsolutePointer.MasksFromFile(
                "0 297.75 819.25 819.25\n3172.75 297.75 819.25 819.25\n3452 -2153.36623 540 540\n152 -2160 540 540\n"), displays);
        Assert.Equal(-2160f, masks[2].Position.Y);                    // stretched up to the Sony's top
        Assert.Equal(-2153.36623f + 540, masks[2].Position.Y + masks[2].Size.Y, 2);   // its bottom stays where it was
        Assert.Equal(new Vector2(0, 297.75f), masks[0].Position);     // far from any side it doesn't touch: unchanged

        foreach (var pen in new[] { new Vector2(3992, -2160), new Vector2(3991.9f, -2159.9f), new Vector2(3754.9f, -2160), new Vector2(3873.5f, -2156) })
        {
            var p = MacOSScreenEdge.SnapToOuterEdge(MacOSScreenEdge.Clamp(pen, displays, desktop), displays);
            p = MacOSScreenEdge.Exclude(p, masks, displays);
            Assert.False(p.X >= 3452 && p.Y < -2153.36623f + 540, $"pen {pen} ended at {p}, inside the top-right patch");
        }
    }

    [Fact]
    public void A_mask_on_the_seam_between_two_screens_may_still_leave_onto_the_other_screen()
    {
        var right = new Rect(new Vector2(1512, 0), new Vector2(1920, 1080));
        var mask = new Rect(new Vector2(1500, 100), new Vector2(30, 200));
        var p = MacOSScreenEdge.Exclude(new Vector2(1527, 150), new[] { mask }, new[] { Main, right });
        Assert.Equal(new Vector2(1530, 150), p);
    }

    [Fact]
    public void Points_inside_are_unchanged_and_below_minimum_are_raised()
    {
        Assert.Equal(new Vector2(700, 400), MacOSScreenEdge.Clamp(new Vector2(700, 400), new[] { Main }, Main));
        Assert.Equal(Vector2.Zero, MacOSScreenEdge.Clamp(new Vector2(-3, -1), new[] { Main }, Main));
    }

    [Fact]
    public void Each_display_has_its_own_edges()
    {
        var displays = new[] { Main, Right };
        // Bottom of the taller right display: clamp to its bottom, not the main display's.
        var p = MacOSScreenEdge.Clamp(new Vector2(2000, 1240), displays, Virtual);
        Assert.Equal(1240 - I, p.Y);
        Assert.Equal(2000, p.X);
        // Main display's bottom edge.
        Assert.Equal(982 - I, MacOSScreenEdge.Clamp(new Vector2(800, 982), displays, Virtual).Y);
        // Below the main display (dead space next to the taller display) goes to the nearest display.
        var q = MacOSScreenEdge.Clamp(new Vector2(800, 1100), displays, Virtual);
        Assert.Equal(982 - I, q.Y);
    }

    [Fact]
    public void Falls_back_to_the_virtual_screen_without_displays()
    {
        var p = MacOSScreenEdge.Clamp(new Vector2(5000, 5000), null, Virtual);
        Assert.Equal(new Vector2(4072 - I, 1240 - I), p);
    }

    static readonly W DockOverlay = new(10, "Dock", 20, 0, 0, 1512, 982);
    static readonly W DockBar = new(10, "Dock", 20, 400, 900, 700, 82);
    static readonly W Popover = new(30, "Safari", 101, 600, 300, 200, 150);
    static readonly W Safari = new(30, "Safari", 0, 100, 100, 900, 700);
    static readonly W Mail = new(40, "Mail", 0, 50, 50, 1200, 800);
    static readonly W Desktop = new(50, "Finder", -2147483603, 0, 0, 1512, 982);
    static readonly W NotificationOverlay = new(771, MacOSWindowPick.NotificationCenterName, 25, 0, 0, 1512, 982);
    static readonly W NotificationBanner = new(771, MacOSWindowPick.NotificationCenterName, 25, 1160, 40, 320, 80);
    static readonly W NotificationPanel = new(771, MacOSWindowPick.NotificationCenterName, 25, 1100, 0, 412, 982);
    static readonly W NotificationClear = new(771, MacOSWindowPick.NotificationCenterName, 25, 0, 0, 1512, 982, Alpha: 0);

    [Fact]
    public void Picks_the_front_most_window_under_the_point_skipping_the_Dock_overlay()
    {
        var list = new List<W> { DockOverlay, Safari, Mail, Desktop };
        Assert.Equal(Safari, MacOSWindowPick.Pick(list, new Vector2(200, 200), new[] { Main }));
        Assert.Equal(Mail, MacOSWindowPick.Pick(list, new Vector2(1100, 600), new[] { Main }));
    }

    [Fact]
    public void Desktop_tap_picks_Finders_desktop_window()
    {
        var list = new List<W> { DockOverlay, Safari, Mail, Desktop };
        Assert.Equal(Desktop, MacOSWindowPick.Pick(list, new Vector2(1400, 900), new[] { Main }));
    }

    [Fact]
    public void Panels_and_popovers_are_not_skipped()
    {
        var list = new List<W> { Popover, Safari };
        Assert.Equal(Popover, MacOSWindowPick.Pick(list, new Vector2(650, 350), new[] { Main }));
    }

    [Fact]
    public void The_Dock_bar_itself_is_kept_but_its_overlay_is_not()
    {
        var list = new List<W> { DockOverlay, DockBar, Safari, Desktop };
        Assert.Equal(DockBar, MacOSWindowPick.Pick(list, new Vector2(500, 950), new[] { Main }));
        // Without display bounds every Dock window is skipped.
        Assert.Equal(Desktop, MacOSWindowPick.Pick(list, new Vector2(500, 950)));
    }

    [Fact]
    public void Transparent_or_empty_windows_and_misses_are_skipped()
    {
        var clear = new W(60, "Ghost", 0, 0, 0, 1512, 982, Alpha: 0);
        var empty = new W(61, "Empty", 0, 0, 0, 0, 0);
        Assert.Equal(Safari, MacOSWindowPick.Pick(new List<W> { clear, empty, Safari }, new Vector2(200, 200), new[] { Main }));
        Assert.Null(MacOSWindowPick.Pick(new List<W> { Safari }, new Vector2(5, 5), new[] { Main }));
    }

    static readonly W ServerShield = new(458, MacOSWindowPick.WindowServerName, 2147483630, 0, 0, 1512, 982);
    static readonly W ServerMenuBar = new(458, MacOSWindowPick.WindowServerName, 24, 0, 0, 1512, 33);

    [Fact]
    public void A_full_screen_Window_Server_window_is_skipped_issue_73()
    {
        var list = new List<W> { ServerShield, Safari, Mail, Desktop };
        Assert.Equal(Safari, MacOSWindowPick.Pick(list, new Vector2(200, 200), new[] { Main }));
        Assert.Equal(Desktop, MacOSWindowPick.Pick(list, new Vector2(1400, 900), new[] { Main }));
    }

    [Fact]
    public void A_small_Window_Server_window_still_stops_the_search_issue_73()
    {
        // A tap on the menu bar must not activate the app behind it.
        var list = new List<W> { ServerMenuBar, Desktop };
        Assert.Equal(ServerMenuBar, MacOSWindowPick.Pick(list, new Vector2(5, 5), new[] { Main }));
        // Without display bounds nothing tells a full-screen window from a small one: keep it.
        Assert.Equal(ServerShield, MacOSWindowPick.Pick(new List<W> { ServerShield, Safari }, new Vector2(200, 200)));
    }

    [Fact]
    public void A_full_screen_Window_Server_window_on_the_next_display_is_skipped_at_the_shared_edge_issue_73()
    {
        var shield = new W(458, MacOSWindowPick.WindowServerName, 2147483630, 1512, -200, 2560, 1440);
        var app = new W(70, "Preview", 0, 1512, 0, 800, 600);
        Assert.Equal(app, MacOSWindowPick.Pick(new List<W> { shield, app }, new Vector2(1512, 300), new[] { Main, Right }));
    }

    [Fact]
    public void A_display_sized_Window_Server_window_that_only_overlaps_is_kept_issue_73()
    {
        // Same size as the display but shifted: it doesn't cover the display, so it still stops the search.
        var shifted = new W(458, MacOSWindowPick.WindowServerName, 2147483630, 700, 0, 1512, 982);
        Assert.Equal(shifted, MacOSWindowPick.Pick(new List<W> { shifted, Safari }, new Vector2(800, 200), new[] { Main }));
    }

    [Fact]
    public void A_full_screen_Notification_Center_overlay_lets_Pick_continue_to_the_app_below()
    {
        // Kert Gartner (V25, PTH-851): a display-covering NC window won Pick; the activator skipped it
        // (not a regular app) and never activated the app under the tap. His log had no bounds/layer/alpha.
        var list = new List<W> { NotificationOverlay, Safari, Mail, Desktop };
        Assert.Equal(Safari, MacOSWindowPick.Pick(list, new Vector2(200, 200), new[] { Main }));
        Assert.Equal(Mail, MacOSWindowPick.Pick(list, new Vector2(1100, 600), new[] { Main }));
        Assert.Equal(Desktop, MacOSWindowPick.Pick(list, new Vector2(1400, 900), new[] { Main }));
    }

    [Fact]
    public void A_transparent_Notification_Center_window_lets_Pick_continue_to_the_app_below()
    {
        var list = new List<W> { NotificationClear, Safari, Desktop };
        Assert.Equal(Safari, MacOSWindowPick.Pick(list, new Vector2(200, 200), new[] { Main }));
    }

    [Fact]
    public void A_banner_sized_opaque_Notification_Center_window_is_not_skipped()
    {
        // Banners, the open panel and widgets must stay: a tap on them must not activate the app underneath.
        var list = new List<W> { NotificationBanner, Safari, Desktop };
        Assert.Equal(NotificationBanner, MacOSWindowPick.Pick(list, new Vector2(1200, 60), new[] { Main }));
        Assert.Equal(NotificationPanel, MacOSWindowPick.Pick(new List<W> { NotificationPanel, Safari, Desktop }, new Vector2(1200, 200), new[] { Main }));
    }
}
