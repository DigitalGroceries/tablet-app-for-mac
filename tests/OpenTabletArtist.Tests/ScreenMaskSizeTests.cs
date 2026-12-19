using OpenTabletArtist.Controls;
using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Digital Groceries 19 Dec 2026 (test build 3a5): a right-click made a 4-pixel dot on the screens drawing.</summary>
public class ScreenMaskSizeTests
{
    static readonly DisplayInfo Sony = new(2, "SONY TV", 3840, 2160, 0, 0, false);

    [Fact]
    public void NewBox_IsAQuarterOfTheShorterSide_CentredOnTheClick()
    {
        var m = ScreenMappingDiagram.NewMaskFor(Sony, 1920, 1080);
        Assert.Equal(540, m.Width); Assert.Equal(540, m.Height);
        Assert.Equal(1920 - 270, m.X); Assert.Equal(1080 - 270, m.Y);
    }

    [Fact]
    public void NewBox_AtACorner_StaysInsideTheScreen()
    {
        var m = ScreenMappingDiagram.NewMaskFor(Sony, 3839, 2159);
        Assert.Equal(3840 - 540, m.X); Assert.Equal(2160 - 540, m.Y);
    }
}
