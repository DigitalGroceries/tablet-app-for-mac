using OpenTabletDriver.Desktop.Interop.Input;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 47 (Reddit u/jhalmos: a pen click on a Tapback bubble in Messages does nothing; the recording showed event number 0 on
/// every pen click, while a real mouse numbers each click): each press gets a new number, and its drags and up the same one.</summary>
public class MacOSMouseEventNumbersTests
{
    [Fact]
    public void Every_click_gets_a_new_number_shared_by_its_down_and_up()
    {
        var n = new MacOSMouseEventNumbers();
        var d1 = n.Down(0); var u1 = n.Up(0);
        var d2 = n.Down(0); var u2 = n.Up(0);
        Assert.Equal(d1, u1);
        Assert.Equal(d2, u2);
        Assert.True(d2 > d1);
        Assert.NotEqual(0, d1);
    }

    [Fact]
    public void A_drag_carries_its_press_number_and_nothing_once_released()
    {
        var n = new MacOSMouseEventNumbers();
        var d = n.Down(0);
        Assert.Equal(d, n.Held(0));
        n.Up(0);
        Assert.Equal(0, n.Held(0));
    }

    [Fact]
    public void Buttons_held_together_keep_their_own_numbers()
    {
        var n = new MacOSMouseEventNumbers();
        var left = n.Down(0); var right = n.Down(1);
        Assert.NotEqual(left, right);
        Assert.Equal(right, n.Up(1));
        Assert.Equal(left, n.Up(0));
    }

    [Fact]
    public void An_up_without_a_seen_down_still_gets_a_number()
    {
        var n = new MacOSMouseEventNumbers();
        Assert.NotEqual(0, n.Up(2));
    }
}
