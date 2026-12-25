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
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V35 #358 (the owner, 17 Dec 2026: "Can you add the same «Peer app» actions to choose from for the pen buttons the way it is
/// for the tablet ExpressKeys?" / "They should work just like they do in the ExperessKeys"): Change…, Long press… and Double press… open
/// the ExpressKey menu: Search tool or action, {App} actions, a separator, Edit…, Clear, Turn off.</summary>
public class PenActionMenuTests
{
    static (TabletDetailViewModel Vm, TabletDetailView View, Window W) Open(string? app)
    {
        _ = new ThemeViewModel();
        var tablet = "Wacom Intuos4 PTK-440 m" + System.Guid.NewGuid().ToString("N")[..6];
        var profile = new Profile { Tablet = tablet, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.TipButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Tip);
        profile.BindingSettings.EraserButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Eraser);
        profile.BindingSettings.PenButtons = new PluginSettingStoreCollection
        {
            PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.PenButton, 1),
            RadialMenuBinding.Make((string?)null),
        };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        if (app != null) PerAppBindingStore.Add(tablet, app, "Adobe Photoshop 2025", "", profile.BindingSettings);
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live),
            editBinding: (b, _) => Task.FromResult<AuxBinding?>(b));
        if (app != null) vm.SelectedAppBundleId = app;
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1100 }; w.Show();
        view.FindControl<RadioButton>("ToolPenButton")?.SetCurrentValue(RadioButton.IsCheckedProperty, true);
        Settle(w);
        vm.SelectPenButton(1); Settle(w);
        return (vm, view, w);
    }

    static void Settle(Window w) { for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }

    // V36 item 57: the new Pen page (the owner's mockup of 24 Dec 2026) has the press boxes instead of the old cards; the same menus.
    static Control Box(TabletDetailView view, string name) => view.GetVisualDescendants().OfType<Control>().First(c => c.Name == name && c.IsEffectivelyVisible);

    static string[] Names(MenuFlyout m) => m.Items.Select(i => i is Separator ? "-" : ((MenuItem)i!).Name ?? "?").ToArray();

    [AvaloniaFact]
    public void With_an_application_the_menu_is_the_ExpressKey_menu_for_every_press()
    {
        using var mac = UiPlatform.PretendMac();
        var (vm, view, w) = Open("com.adobe.Photoshop");
        foreach (var (box, press) in new[] { ("PenV2SingleBox", PenPress.Main), ("PenV2OtherBoxDouble", PenPress.Double), ("PenV2TripleBox", PenPress.Triple), ("PenV2OtherBox", PenPress.Long) })
        {
            var menu = PenActionMenu.OpenAt(Box(view, box), vm.SelectedPenRow!, press);
            Settle(w);
            Assert.Equal(new[] { "KeyActionsFind", "KeyActionsMenu", "-", PenActionMenu.EditName, PenActionMenu.ClearName, PenActionMenu.ToggleName }, Names(menu));
            Assert.Equal("Search tool or action", ((MenuItem)menu.Items[0]!).Header);
            Assert.Equal("Photoshop actions", ((MenuItem)menu.Items[1]!).Header);
            Assert.Equal("Edit…", ((MenuItem)menu.Items[3]!).Header);
            Assert.Equal("Clear", ((MenuItem)menu.Items[4]!).Header);
            menu.Hide(); Settle(w);
        }
        w.Close();
    }

    [AvaloniaFact]
    public void On_All_the_menu_has_Edit_Clear_and_Turn_off_only()
    {
        using var mac = UiPlatform.PretendMac();
        var (vm, view, w) = Open(null);
        var menu = PenActionMenu.OpenAt(Box(view, "PenV2SingleBox"), vm.SelectedPenRow!, PenPress.Main);
        Settle(w);
        Assert.Equal(new[] { PenActionMenu.EditName, PenActionMenu.ClearName, PenActionMenu.ToggleName }, Names(menu));
        var toggle = (MenuItem)menu.Items[2]!;
        Assert.Equal("Turn off", toggle.Header);
        Assert.True(toggle.IsEnabled);   // V36 item 68 (the owner 24 Dec 2026: "the single press buttons menu the On and Off dont work and is greyd out")
        menu.Hide(); w.Close();
    }

    [AvaloniaFact]
    public async Task Picking_an_action_sets_that_press_to_its_shortcut()
    {
        using var mac = UiPlatform.PretendMac();
        var (vm, view, w) = Open("com.adobe.Photoshop");
        var list = AppActions.For("com.adobe.Photoshop")!;
        var undo = list.All.First(a => a.Name == "Undo");
        var row = vm.SelectedPenRow!;
        await row.ChooseAppAction(PenPress.Main, undo); Settle(w);
        Assert.Equal("Undo", vm.SelectedPenRow!.CardLabel);   // the action's name, as on an ExpressKey
        var main = AuxKeyBinding.ReadBinding(vm.SelectedPenRow!.Store)!;
        Assert.Equal(AuxKind.Keyboard, main.Kind);
        Assert.Equal(undo.Combo, main.Combo);

        await vm.SelectedPenRow!.ChooseAppAction(PenPress.Long, undo); Settle(w);
        Assert.True(vm.SelectedPenRow!.LongPressOn);
        Assert.Equal(undo.Combo, vm.SelectedPenRow.LongPress.Combo);
        Assert.Equal("Undo", vm.SelectedPenRow.LongPressScreen);

        await vm.SelectedPenRow!.ChooseAppAction(PenPress.Double, undo); Settle(w);
        Assert.True(vm.SelectedPenRow!.DoublePressOn);
        Assert.Equal(undo.Combo, vm.SelectedPenRow.DoublePress.Combo);

        // Turn off keeps the action (as on an ExpressKey); Clear empties it and leaves the switch Off
        Assert.Equal("Turn off", vm.SelectedPenRow!.ToggleHeader(PenPress.Long));
        await vm.SelectedPenRow!.TogglePress(PenPress.Long); Settle(w);
        Assert.False(vm.SelectedPenRow!.LongPressOn);
        Assert.True(vm.SelectedPenRow.LongPress.IsBound);
        Assert.Equal("Turn on", vm.SelectedPenRow.ToggleHeader(PenPress.Long));
        await vm.SelectedPenRow!.ClearPress(PenPress.Double); Settle(w);
        Assert.False(vm.SelectedPenRow!.DoublePressOn);
        Assert.False(vm.SelectedPenRow.DoublePress.IsBound);
        await vm.SelectedPenRow!.ClearPress(PenPress.Main); Settle(w);
        Assert.Null(vm.SelectedPenRow!.Store);
        Assert.Null(vm.SelectedPenRow.MainName);   // Clear takes the name too
        // the Default button (as in 3a3) also removes a picked action's name
        await vm.SelectedPenRow!.ChooseAppAction(PenPress.Main, undo); Settle(w);
        Assert.Equal("Undo", vm.SelectedPenRow!.CardLabel);
        await vm.SelectedPenRow!.SetAutoCommand.ExecuteAsync(null); Settle(w);
        Assert.Null(vm.SelectedPenRow!.MainName);
        w.Close();
    }
}
