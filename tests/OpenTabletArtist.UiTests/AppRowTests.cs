using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using OtdInterop;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 #296-#298 (Digital Groceries 3 Dec 2026): the Application row: "rearrange the order of the applications by dragging
/// the icons", "right click an application icon and delete / remove the app from the list", "right click an empty space in the
/// application icons row and add a new app to the list".</summary>
public class AppRowTests
{
    private static readonly string[] Apps = { "com.adobe.Photoshop", "com.apple.logic10", "com.cockos.reaper" };

    private static (TabletDetailViewModel Vm, string Tablet) Editor()
    {
        var tablet = "TestTablet-AppRow-" + Guid.NewGuid().ToString("N")[..8];
        var profile = new Profile
        {
            OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)),
            Tablet = tablet,
        };
        profile.BindingSettings.AuxButtons = new PluginSettingStoreCollection();
        profile.BindingSettings.AuxButtons.Add(AuxKeyBinding.MakeKeyBinding("Space")!);
        var s = new Settings { Profiles = new ProfileCollection { profile } };
        foreach (var a in Apps) PerAppBindingStore.Add(tablet, a, a.Split('.').Last(), "", s.Profiles[0].BindingSettings);
        var vm = new TabletDetailViewModel(s.Profiles[0], s, applyAction: _ => Task.FromResult(SettingsApplyOutcome.Live));
        return (vm, tablet);
    }

    private static string[] Order(string tablet) => PerAppBindingStore.List(tablet).Select(p => p.BundleId).ToArray();

    [AvaloniaFact]
    public void MoveApp_ChangesAndKeepsTheOrder()
    {
        var (vm, tablet) = Editor();
        vm.SelectedAppBundleId = Apps[1];
        Assert.True(vm.MoveApp(Apps[2], 0));
        Assert.Equal(new[] { Apps[2], Apps[0], Apps[1] }, Order(tablet));
        Assert.Equal(new[] { Apps[2], Apps[0], Apps[1] }, vm.AppProfiles.Select(t => t.BundleId).ToArray());
        Assert.Equal(Apps[1], vm.SelectedAppBundleId);                 // the selection stays
        Assert.False(vm.MoveApp(Apps[2], 0));                          // already there
        Assert.True(vm.MoveApp(Apps[2], 99));                          // past the end = last
        Assert.Equal(Apps[2], Order(tablet).Last());
        Assert.False(vm.MoveApp("com.example.none", 0));
    }

    [AvaloniaFact]
    public async Task RemoveApp_RemovesAnyTile_NotOnlyTheSelectedOne()
    {
        var (vm, tablet) = Editor();
        vm.SelectedAppBundleId = Apps[0];
        Assert.True(await vm.RemoveAppAsync(Apps[2], ask: false));
        Assert.Equal(new[] { Apps[0], Apps[1] }, Order(tablet));
        Assert.Equal(Apps[0], vm.SelectedAppBundleId);
        Assert.True(await vm.RemoveAppAsync(Apps[0], ask: false));     // the selected one: back to All
        Assert.Null(vm.SelectedAppBundleId);
        Assert.Equal(new[] { Apps[1] }, Order(tablet));
    }

    private static async Task<(Window W, TabletDetailView View)> Show(TabletDetailViewModel vm)
    {
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1400, Height = 900 };
        w.Show();
        for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); await Task.Delay(10, TestContext.Current.CancellationToken); }
        return (w, view);
    }

    [AvaloniaFact]
    public async Task RightClickMenus_RemoveOnATile_AddOnTheRowAndATile()
    {
        var (vm, _) = Editor();
        var (w, view) = await Show(vm);
        var well = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ApplicationWell");
        var rowItems = well.ContextMenu!.Items.OfType<MenuItem>().ToList();
        Assert.Single(rowItems);
        Assert.Equal("Add an application…", rowItems[0].Header);

        var host = view.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "AppTilesHost");
        var tiles = host.GetVisualDescendants().OfType<RadioButton>().ToList();
        Assert.Equal(Apps.Length, tiles.Count);
        tiles[1].ContextMenu!.Open(tiles[1]);
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var items = tiles[1].ContextMenu!.Items.OfType<MenuItem>().ToList();
        Assert.Equal("Remove logic10 from the list", items[0].Header);
        Assert.Equal(Apps[1], items[0].Tag);
        Assert.Equal("Add an application…", items[1].Header);
        tiles[1].ContextMenu!.Close();
        w.Close();
    }

    [AvaloniaFact]
    public async Task DraggingTheFirstTilePastTheThird_PutsItLast()
    {
        var (vm, tablet) = Editor();
        var (w, view) = await Show(vm);
        var host = view.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "AppTilesHost");
        var tiles = host.GetVisualDescendants().OfType<RadioButton>().ToList();
        Point Mid(Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        var from = Mid(tiles[0]);
        var past = Mid(tiles[2]) + new Point(tiles[2].Bounds.Width / 2 - 2, 0);
        w.MouseDown(from, MouseButton.Left);
        for (double x = from.X; x <= past.X; x += 10) { w.MouseMove(new Point(x, from.Y)); Dispatcher.UIThread.RunJobs(); }
        w.MouseMove(past);
        w.MouseUp(past, MouseButton.Left);
        for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(10, TestContext.Current.CancellationToken); }
        Assert.Equal(new[] { Apps[1], Apps[2], Apps[0] }, Order(tablet));
        Assert.Null(vm.SelectedAppBundleId);    // dragging didn't select it
        w.Close();
    }
}
