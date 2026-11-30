using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Version 31 test build 2 (the owner's report of 30 Nov 2026; the same on a PTH-460): the radial menu's Undo
/// and Redo did nothing in Scribble, because the pen tap that picked the slice was also drawn on the canvas.</summary>
public class MenuTapGuardTests
{
    [Fact]
    public void A_tap_that_starts_on_the_menu_is_kept_off_the_canvas_until_the_tip_lifts()
    {
        var g = new MenuTapGuard(); int asked = 0;
        bool OnMenu() { asked++; return true; }
        Assert.False(g.Skip(false, OnMenu));          // hovering
        Assert.True(g.Skip(true, OnMenu));            // tip down on the menu
        Assert.True(g.Skip(true, () => false));       // still the same press, even if the pen slid off the menu
        Assert.False(g.Skip(false, OnMenu));          // tip up
        Assert.Equal(1, asked);                        // asked once, when the tip went down
    }

    [Fact]
    public void A_stroke_that_starts_beside_the_menu_is_drawn_even_when_it_crosses_the_menu()
    {
        var g = new MenuTapGuard();
        Assert.False(g.Skip(true, () => false));
        Assert.False(g.Skip(true, () => true));
        Assert.False(g.Skip(false, () => true));
    }

    [Fact]
    public void The_next_stroke_after_a_menu_tap_is_drawn_again()
    {
        var g = new MenuTapGuard();
        Assert.True(g.Skip(true, () => true));
        Assert.False(g.Skip(false, () => true));
        Assert.False(g.Skip(true, () => false));
    }
}
