using System.Numerics;
using OpenTabletArtist.Domain;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 45 (Reddit user Brilliant-Tie-1856: "long press button 1 and then have an option to swipe left and right to go forwards
/// and backwards"; design agreed by OpenClaude and Grok Bot): Move pen to go back / forward.</summary>
public class PenSwipeTests
{
    [Theory]
    [InlineData(-15f, 0f, -1)]     // 15 mm left = back
    [InlineData(16f, 3f, 1)]       // right, a little up = forward
    [InlineData(14f, 0f, 0)]       // not far enough
    [InlineData(-16f, 12f, 0)]     // too diagonal (|dx| < 1.5 |dy|)
    [InlineData(0f, -30f, 0)]      // straight up
    public void A_swipe_is_15mm_and_mostly_sideways(float x, float y, int expected) =>
        Assert.Equal(expected, PenScrollMath.Swipe(new Vector2(x, y)));

    [Fact]
    public void Back_and_forward_are_Cmd_brackets() =>
        Assert.Equal(("Application+LeftBracket", "Application+RightBracket"), (PenScrollMath.SwipeBackKeys, PenScrollMath.SwipeForwardKeys));

    [Fact]
    public void The_Scroll_tab_choice_is_saved_and_read_back()
    {
        var store = AuxKeyBinding.MakeBinding(new AuxBinding(AuxKind.Scroll, AuxCombo.Unbound, AuxKeyBinding.None, PenScrollBinding.SwipeValue))!;
        Assert.True(PenScrollBinding.Is(store));
        Assert.True(PenScrollBinding.IsSwipe(store));
        Assert.Equal(PenScrollBinding.SwipeValue, AuxKeyBinding.ReadBinding(store)!.Scroll);
        Assert.Equal("Move pen to go back / forward", AuxKeyBinding.Describe(AuxKeyBinding.ReadBinding(store)!));
        Assert.False(PenScrollBinding.IsSwipe(PenScrollBinding.Make()));   // plain Move pen to scroll is not a swipe
    }

    [Fact]
    public void A_swipe_on_a_long_press_installs_the_movement_filter()
    {
        var p = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        p.BindingSettings.PenButtons.Add(null); p.BindingSettings.PenButtons.Add(null);
        p.BindingSettings.PenButtonLongPress = new PluginSettingStoreCollection { PenScrollBinding.Make(axes: PenScrollAxes.Swipe), null };
        Assert.True(PenScrollBinding.SyncFilter(p));
        Assert.Contains(p.Filters, f => f?.Path == PenScrollBinding.FilterTypeName);
    }
}
