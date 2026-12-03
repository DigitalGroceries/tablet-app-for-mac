using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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

/// <summary>V33 #293 (Digital Groceries 3 Dec 2026: "a search option in that menu that is smart enough to understand what action or tool
/// the user looks for"; his name for it: "Search tool or action"): the key's menu starts with it; typed words list the actions;
/// picking one sets the key and its label, as picking from the sub-menus does.</summary>
public class KeyActionSearchTests
{
    private const string Photoshop = "com.adobe.Photoshop";

    private static TabletDetailViewModel EditorWithPhotoshop()
    {
        var tablet = "TestTablet-ActionSearch-" + Guid.NewGuid().ToString("N")[..8];
        var profile = new Profile
        {
            OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)),
            Tablet = tablet,
        };
        profile.BindingSettings.AuxButtons = new PluginSettingStoreCollection();
        foreach (var k in new[] { "Space", "R", "Enter" }) profile.BindingSettings.AuxButtons.Add(AuxKeyBinding.MakeKeyBinding(k)!);
        var s = new Settings { Profiles = new ProfileCollection { profile } };
        PerAppBindingStore.Add(tablet, Photoshop, "Adobe Photoshop 2025", "", s.Profiles[0].BindingSettings);
        var vm = new TabletDetailViewModel(s.Profiles[0], s, applyAction: _ => Task.FromResult(SettingsApplyOutcome.Live));
        vm.SelectedAppBundleId = Photoshop;
        return vm;
    }

    private static async Task Settle()
    {
        for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(10, TestContext.Current.CancellationToken); }
    }

    [AvaloniaFact]
    public void TheKeysMenu_StartsWith_SearchToolOrAction()
    {
        var vm = EditorWithPhotoshop();
        var menu = new MenuFlyout();
        menu.Items.Add(new MenuItem { Header = "Edit…" });
        KeyActionMenu.Fill(menu, vm.AuxButtons[0]);
        var first = Assert.IsType<MenuItem>(menu.Items[0]);
        Assert.Equal(KeyActionSearch.FindItemName, first.Name);
        Assert.Equal("Search tool or action", first.Header);
        Assert.Equal("Photoshop actions", Assert.IsType<MenuItem>(menu.Items[1]).Header);
        // opening the menu again doesn't add a second one
        KeyActionMenu.Fill(menu, vm.AuxButtons[0]);
        Assert.Single(menu.Items.OfType<MenuItem>(), i => i.Name == KeyActionSearch.FindItemName);
    }

    [AvaloniaFact]
    public async Task TypingColourPicker_ListsTheEyedropper_AndPickingItSetsTheKey()
    {
        var vm = EditorWithPhotoshop();
        var key = vm.AuxButtons[1];
        bool closed = false;
        var panel = KeyActionSearch.Build(key, key.Actions!, () => closed = true);
        var w = new Window { Content = panel, Width = 500, Height = 600 };
        w.Show();
        await Settle();
        var box = panel.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == KeyActionSearch.BoxName);
        var results = panel.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == KeyActionSearch.ResultsName);

        box.Text = "colour picker";
        await Settle();
        var first = Assert.IsType<Button>(results.Children[0]);
        Assert.Equal("Eyedropper Tool", ((AppAction)first.Tag!).Name);

        first.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle();
        Assert.True(closed);
        Assert.Equal("I", vm.AuxButtons[1].Summary);
        Assert.Equal("Eyedropper Tool", vm.AuxButtons[1].CustomName);
        w.Close();
    }

    [AvaloniaFact]
    public async Task NothingFound_SaysSo()
    {
        var vm = EditorWithPhotoshop();
        var key = vm.AuxButtons[0];
        var panel = KeyActionSearch.Build(key, key.Actions!, () => { });
        var w = new Window { Content = panel, Width = 500, Height = 600 };
        w.Show();
        await Settle();
        var box = panel.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == KeyActionSearch.BoxName);
        var nothing = panel.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == KeyActionSearch.NothingName);
        Assert.False(nothing.IsVisible);
        box.Text = "zzzzqq";
        await Settle();
        Assert.True(nothing.IsVisible);
        w.Close();
    }
}
