using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 48 M1 (the owner's test 23 Dec 2026: "Adding any value by keyboard should be equal to right mouse qlick creating a new
/// patch"): which patch a typed X / Y / Width / Height goes to.</summary>
public class PatchTypingTargetTests
{
    private static readonly Avalonia.Rect Screen = new(0, 0, 1728, 1117);

    [Fact]
    public void No_patch_makes_one_the_size_of_a_right_click_patch_in_the_middle()
    {
        var (list, index, created) = ScreenMasks.TypingTarget(new ScreenMasks.Mask[0], -1, Screen);
        Assert.True(created);
        Assert.Single(list);
        Assert.Equal(0, index);
        var m = list[0];
        Assert.Equal(1117 / 4.0, m.Width, 3);
        Assert.Equal(m.Width, m.Height, 3);
        Assert.Equal(1728 / 2.0, m.X + m.Width / 2, 3);
        Assert.Equal(1117 / 2.0, m.Y + m.Height / 2, 3);
    }

    [Fact]
    public void Patches_but_none_chosen_use_the_last_one_added()
    {
        var masks = new[] { new ScreenMasks.Mask(0, 0, 100, 100), new ScreenMasks.Mask(400, 300, 200, 150) };
        var (list, index, created) = ScreenMasks.TypingTarget(masks, -1, Screen);
        Assert.False(created);
        Assert.Equal(2, list.Count);
        Assert.Equal(1, index);
    }

    [Fact]
    public void The_chosen_patch_is_used()
    {
        var masks = new[] { new ScreenMasks.Mask(0, 0, 100, 100), new ScreenMasks.Mask(400, 300, 200, 150) };
        var (_, index, created) = ScreenMasks.TypingTarget(masks, 0, Screen);
        Assert.False(created);
        Assert.Equal(0, index);
    }
}
