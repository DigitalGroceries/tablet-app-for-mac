using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 30 (a) (Grok Bot's check of OpenTabletDriver's unreleased 0.6.x branch, 21 Dec 2026): Intuos Pro PTH-460 and PTH-660 have finger
/// touch; their tablet files now say so (the same Touch sizes as upstream), so the app's About shows touch for them.</summary>
public class PthTouchSpecTests
{
    [Theory]
    [InlineData("Wacom PTH-460", 159.6, 99.75, 6399u, 3999u)]
    [InlineData("Wacom PTH-660", 224, 148, 8959u, 5919u)]
    public void Intuos_Pro_has_its_touch_size(string tablet, double w, double h, uint maxX, uint maxY)
    {
        var t = OfflineTablet.ConfigFor(tablet)!.Specifications.Touch;
        Assert.NotNull(t);
        Assert.Equal(w, t!.Width, 2); Assert.Equal(h, t.Height, 2);
        Assert.Equal(maxX, (uint)t.MaxX); Assert.Equal(maxY, (uint)t.MaxY);
    }
}
