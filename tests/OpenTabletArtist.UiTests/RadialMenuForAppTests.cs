using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Headless.XUnit;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletDriver.Desktop.Profiles;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 #312/#313 (Digital Groceries 4 Dec 2026, testing build 11): the radial pop-up shows the slices of the application under the
/// pen (bringing it to the front), and over the Tablet app those of the application chosen in its Application row.</summary>
[Collection("AppSettings")]
public class RadialMenuForAppTests : IDisposable
{
    private readonly string _tablet = "TestTablet-ForApp-" + Guid.NewGuid().ToString("N")[..8];
    private readonly string _full;
    private readonly List<int> _broughtToFront = new();
    private const int Own = 100, Logic = 200, Photoshop = 300;

    public RadialMenuForAppTests()
    {
        var key = RadialMenuShare.AppKey("com.apple.logic10")!;
        var menu = RadialMenuDefaults.Create(Localizer.Te);
        menu.Slices[0].PerApp = new Dictionary<string, RadialSlice>(StringComparer.Ordinal) { [key] = new RadialSlice { Label = "Play / Stop" } };
        _full = RadialMenuJson.Serialize(menu);
        AppSettings.Set(RadialMenuShare.Key(_tablet), _full);
        RadialMenuForApp.Tablet = () => _tablet;
        RadialMenuForApp.AllBindings = () => null;
        RadialMenuForApp.OwnPid = Own;
        RadialMenuForApp.BundleOf = pid => pid switch { Logic => "com.apple.logic10", Photoshop => "com.adobe.Photoshop", _ => null };
        RadialMenuForApp.BringToFront = pid => { _broughtToFront.Add(pid); return true; };
        RadialMenuForApp.FrontPid = () => Photoshop;
    }

    public void Dispose()
    {
        AppSettings.Remove(RadialMenuShare.Key(_tablet));
        RadialMenuForApp.Tablet = null; RadialMenuForApp.AllBindings = null; RadialMenuForApp.ChosenApp = null;
        RadialMenuForApp.OwnerAt = Services.MacDesktop.WindowOwnerAt;
        RadialMenuForApp.BundleOf = MacFrontmostApp.BundleIdOf;
        RadialMenuForApp.BringToFront = Services.MacDesktop.Activate;
        RadialMenuForApp.FrontPid = () => Services.MacDesktop.RememberedFrontPid;
        RadialMenuForApp.OwnPid = Environment.ProcessId;
    }

    private static string First(string json) => RadialMenuJson.Parse(json).Slices[0].Label;
    private string Base => RadialMenuJson.ForApp(_full, null);

    [AvaloniaFact]
    public void Over_Logics_window_the_pop_up_has_Logics_slices_and_Logic_comes_to_the_front()
    {
        RadialMenuForApp.OwnerAt = _ => Logic;
        var menu = RadialMenuForApp.MenuFor(new Point(10, 10), Base);
        Assert.Equal("Play / Stop", First(menu!));
        Assert.Equal(new[] { Logic }, _broughtToFront);
    }

    [AvaloniaFact]
    public void Over_the_Tablet_app_with_Logic_chosen_the_pop_up_has_Logics_slices()
    {
        RadialMenuForApp.OwnerAt = _ => Own;
        RadialMenuForApp.ChosenApp = () => "com.apple.logic10";
        Assert.Equal("Play / Stop", First(RadialMenuForApp.MenuFor(new Point(10, 10), Base)!));
        Assert.Empty(_broughtToFront);                    // the Tablet app stays where it is
        RadialMenuForApp.ChosenApp = () => null;          // All chosen: the shared slices, already shown
        Assert.Null(RadialMenuForApp.MenuFor(new Point(10, 10), Base));
    }

    [AvaloniaFact]
    public void Over_another_app_with_Logics_slices_shown_the_pop_up_goes_back_to_the_shared_ones()
    {
        RadialMenuForApp.OwnerAt = _ => Photoshop;        // in front already: not brought again
        var logicMenu = RadialMenuJson.ForApp(_full, RadialMenuShare.AppKey("com.apple.logic10"));
        var menu = RadialMenuForApp.MenuFor(new Point(10, 10), logicMenu);
        Assert.NotEqual("Play / Stop", First(menu!));
        Assert.Empty(_broughtToFront);
    }
}
