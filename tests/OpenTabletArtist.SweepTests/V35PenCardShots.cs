using Avalonia;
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

namespace OpenTabletArtist.SweepTests;

/// <summary>Pictures for V35 #342b (Digital Groceries' own mockup, 17 Dec 2026): one card for the pen button chosen on the pen picture,
/// with the Long press and Double press switches, for a three-button pen on its factory settings.</summary>
public class V35PenCardShots
{
    [AvaloniaFact(Skip = "Old Pen page layout, replaced by the owner's new Pen page (V36 item 57, 24 Dec 2026); see NewPenPageTests")]
    public void One_card_for_the_chosen_button()
    {
        using var mac = UiPlatform.PretendMac();
        _ = new ThemeViewModel();
        var profile = new Profile { Tablet = "Wacom PTH-460", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.TipButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Tip);
        profile.BindingSettings.EraserButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Eraser);
        profile.BindingSettings.PenButtons = new PluginSettingStoreCollection
        {
            HoldKeyboardBinding.Make(),                 // factory button 1: right click, hold for the keyboard
            RadialMenuBinding.Make((string?)null),      // factory button 2: the radial menu
            null,
        };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live),
            editBinding: (b, _) => Task.FromResult<AuxBinding?>(b));
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1100 }; w.Show();
        view.FindControl<RadioButton>("ToolPenButton")?.SetCurrentValue(RadioButton.IsCheckedProperty, true);
        void Settle() { for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }
        Settle();

        var dir = System.Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-35-shots";
        System.IO.Directory.CreateDirectory(dir);

        vm.SelectPenButton(2);
        Settle();
        Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)!.Save($"{dir}/v35-pen-card-button-2.png");
        var cards = view.GetVisualDescendants().OfType<PenSwitchCard>().Where(c => c.IsEffectivelyVisible && c.DataContext is PenSwitchRowViewModel { Kind: PenSwitchKind.PenButton }).ToList();
        Assert.Single(cards);
        Assert.Equal(2, ((PenSwitchRowViewModel)cards[0].DataContext!).PenButtonIndex);

        vm.SelectPenButton(1);
        Settle();
        Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)!.Save($"{dir}/v35-pen-card-button-1.png");
        Assert.True(vm.SelectedPenRow!.LongPressOn);   // the factory hold-for-keyboard reads as Long press On
        Assert.Equal(AuxKind.OnScreenKeyboard, vm.SelectedPenRow.LongPress.Kind);
        w.Close();
    }

    /// <summary>V35 #342c-3/#342c-4 (the owner, test build 3a2: "A whole button is missing"; "Make it permanent now"; the title
    /// on two centred lines): Button 1 on its default shows Default greyed out, in the same place as Button 2's.</summary>
    [AvaloniaFact(Skip = "Old Pen page layout, replaced by the owner's new Pen page (V36 item 57, 24 Dec 2026); see NewPenPageTests")]
    public void Button_1_on_its_default_shows_Default_greyed_out()
    {
        using var mac = UiPlatform.PretendMac();
        _ = new ThemeViewModel();
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.TipButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Tip);
        profile.BindingSettings.EraserButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Eraser);
        profile.BindingSettings.PenButtons = new PluginSettingStoreCollection
        {
            PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.PenButton, 1),   // on its default
            RadialMenuBinding.Make((string?)null),
        };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live),
            editBinding: (b, _) => Task.FromResult<AuxBinding?>(b));
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1100 }; w.Show();
        view.FindControl<RadioButton>("ToolPenButton")?.SetCurrentValue(RadioButton.IsCheckedProperty, true);
        void Settle() { for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }
        Settle();
        var dir = System.Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-35-shots";
        System.IO.Directory.CreateDirectory(dir);
        Button Def() => view.GetVisualDescendants().OfType<PenSwitchCard>()
            .First(c => c.IsEffectivelyVisible && c.DataContext is PenSwitchRowViewModel { Kind: PenSwitchKind.PenButton })
            .FindControl<Button>("BtnDefault")!;
        vm.SelectPenButton(1); Settle();
        Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)!.Save($"{dir}/v35-3a3-button-1-default.png");
        var d1 = Def(); Assert.True(d1.IsEffectivelyVisible); Assert.False(d1.IsEffectivelyEnabled);
        var x1 = d1.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value;
        vm.SelectPenButton(2); Settle();
        Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)!.Save($"{dir}/v35-3a3-button-2.png");
        var d2 = Def(); Assert.True(d2.IsEffectivelyVisible); Assert.True(d2.IsEffectivelyEnabled);
        var x2 = d2.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value;
        Assert.Equal(x2.X, x1.X, 1); Assert.Equal(x2.Y, x1.Y, 1);
        vm.PenButton2Pressed = true; Settle();
        Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)!.Save($"{dir}/v35-3a3-button-2-pressed.png");
        w.Close();
    }

    /// <summary>V35 #358 (the owner: "They should work just like they do in the ExperessKeys"): Change… on a pen button with Photoshop
    /// chosen opens the ExpressKey menu, Photoshop actions ▸ Edit open.</summary>
    [AvaloniaFact(Skip = "Old Pen page layout, replaced by the owner's new Pen page (V36 item 57, 24 Dec 2026); see NewPenPageTests")]
    public void Pen_button_menu_with_Photoshop()
    {
        using var mac = UiPlatform.PretendMac();
        _ = new ThemeViewModel();
        var tablet = "Wacom Intuos4 PTK-440 s" + System.Guid.NewGuid().ToString("N")[..6];
        var profile = new Profile { Tablet = tablet, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.TipButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Tip);
        profile.BindingSettings.EraserButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Eraser);
        profile.BindingSettings.PenButtons = new PluginSettingStoreCollection
        {
            PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.PenButton, 1),
            RadialMenuBinding.Make((string?)null),
        };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        PerAppBindingStore.Add(tablet, "com.adobe.Photoshop", "Adobe Photoshop 2025", "", profile.BindingSettings);
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live),
            editBinding: (b, _) => Task.FromResult<AuxBinding?>(b));
        vm.SelectedAppBundleId = "com.adobe.Photoshop";
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1100 }; w.Show();
        view.FindControl<RadioButton>("ToolPenButton")?.SetCurrentValue(RadioButton.IsCheckedProperty, true);
        void Settle() { for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }
        Settle();
        vm.SelectPenButton(1); Settle();
        var card = view.GetVisualDescendants().OfType<PenSwitchCard>()
            .First(c => c.IsEffectivelyVisible && c.DataContext is PenSwitchRowViewModel { Kind: PenSwitchKind.PenButton });
        var menu = PenActionMenu.Open(card.FindControl<Button>("BtnChange")!, (PenSwitchRowViewModel)card.DataContext!, PenPress.Main);
        Settle();
        var top = menu.Items.OfType<MenuItem>().First(m => m.Name == "KeyActionsMenu");
        top.IsSubMenuOpen = true; Settle();
        top.Items.OfType<MenuItem>().First().IsSubMenuOpen = true; Settle();
        var dir = System.Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-35-shots";
        System.IO.Directory.CreateDirectory(dir);
        Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)!.Save($"{dir}/v35-358-pen-menu.png");
        menu.Hide(); w.Close();
    }
}
