using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Digital Groceries 19 Dec 2026: screens can get a name of their own on the Mapping page.</summary>
public class DisplayNamesTests
{
    static readonly DisplayInfo Sony = new(2, "SONY TV", 3840, 2160, 0, 0, false);
    static readonly DisplayInfo Mac = new(1, "Built-in Retina Display", 1728, 1117, 0, 0, true);

    [Fact] public void OwnName_WhenNoneGiven() => Assert.Equal("SONY TV", DisplayNames.Title(Sony, null));
    [Fact] public void CustomName_Wins() => Assert.Equal("Big screen", DisplayNames.Title(Sony, "Big screen"));
    [Fact] public void MainScreen_KeepsItsMark() => Assert.Equal("Laptop (PRIMARY)", DisplayNames.Title(Mac, "Laptop"));
    [Fact] public void Key_FollowsNameAndSize_NotNumber() =>
        Assert.Equal(DisplayNames.KeyFor(Sony), DisplayNames.KeyFor(Sony with { Number = 5 }));
}
