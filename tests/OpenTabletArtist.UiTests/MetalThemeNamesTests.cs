using System.Linq;
using Avalonia.Headless.XUnit;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V32 (Digital Groceries, 1 Dec 2026: "They should be Light brushed and Dark brushed metal themes."): the two metal
/// themes are named for what they are, light and dark brushed metal.</summary>
public class MetalThemeNamesTests
{
    [AvaloniaFact]
    public void The_metal_themes_are_light_and_dark_brushed_metal()
    {
        var options = new ThemeViewModel().ThemeOptions;
        Assert.Equal("Light brushed metal", options.Single(o => o.Id == ThemeService.MetalLight).Label);
        Assert.Equal("Dark brushed metal", options.Single(o => o.Id == ThemeService.MetalDark).Label);
    }
}
