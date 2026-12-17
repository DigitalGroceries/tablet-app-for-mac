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
    [AvaloniaFact]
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
}
