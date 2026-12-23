using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 48 M2 (the owner's test 23 Dec 2026: "Selected patch should be able to be moved and repositioned with the keyboard arrow keys
/// 1 pixelper click or 10 pixels per click if Shift+arrow key are held together"): one arrow press moves the patch, kept on the screen.</summary>
public class PatchNudgeTests
{
    private static readonly Avalonia.Rect Screen = new(0, 0, 1728, 1117);
    private static readonly ScreenMasks.Mask Patch = new(100, 200, 50, 40);

    [Theory]
    [InlineData(1, 0, 101, 200)]
    [InlineData(-1, 0, 99, 200)]
    [InlineData(0, -10, 100, 190)]
    [InlineData(0, 10, 100, 210)]
    public void Moves_by_the_step_and_keeps_its_size(double dx, double dy, double x, double y)
    {
        var m = ScreenMasks.Nudge(Patch, Screen, dx, dy);
        Assert.Equal(new ScreenMasks.Mask(x, y, 50, 40), m);
    }

    [Fact]
    public void Stops_at_the_screen_edges()
    {
        Assert.Equal(0, ScreenMasks.Nudge(Patch, Screen, -500, 0).X);
        Assert.Equal(1728 - 50, ScreenMasks.Nudge(Patch, Screen, 5000, 0).X);
        Assert.Equal(0, ScreenMasks.Nudge(Patch, Screen, 0, -500).Y);
        Assert.Equal(1117 - 40, ScreenMasks.Nudge(Patch, Screen, 0, 5000).Y);
    }
}
