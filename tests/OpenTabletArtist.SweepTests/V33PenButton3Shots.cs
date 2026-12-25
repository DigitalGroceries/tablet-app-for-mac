using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>Picture for V33 #268 (Digital Groceries, 2 Dec 2026: "we need a button 3 added to the pen as some pens have 3 buttons"): a tablet whose
/// pen has three buttons (the 2025 Intuos Pro's Pro Pen 3) gets a BUTTON 3 card and a "3" on the pen picture; a two-button pen doesn't.</summary>
public class V33PenButton3Shots
{
    private static (TabletDetailViewModel, TabletDetailView, Window) Open(int buttons)
    {
        _ = new ThemeViewModel();
        var profile = new Profile { Tablet = "Wacom PTK-670", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.TipButton ??= OpenTabletArtist.Domain.PenSwitchBinding.MakeAdaptiveBinding(OpenTabletArtist.Domain.PenSwitchKind.Tip);
        profile.BindingSettings.EraserButton ??= OpenTabletArtist.Domain.PenSwitchBinding.MakeAdaptiveBinding(OpenTabletArtist.Domain.PenSwitchKind.Eraser);
        profile.BindingSettings.PenButtons = new PluginSettingStoreCollection();
        for (int i = 0; i < buttons; i++) profile.BindingSettings.PenButtons.Add(null);
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live));
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1100 }; w.Show();
        view.FindControl<RadioButton>("ToolPenButton")?.SetCurrentValue(RadioButton.IsCheckedProperty, true);
        for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        return (vm, view, w);
    }

    [AvaloniaTheory(Skip = "Old Pen page layout, replaced by the owner's new Pen page (V36 item 57, 24 Dec 2026); see NewPenPageTests")]
    [InlineData(3, true)]
    [InlineData(2, false)]
    public void Button_3_shows_only_for_a_three_button_pen(int buttons, bool shown)
    {
        var (vm, view, w) = Open(buttons);
        if (shown)
        {
            var dir = System.Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-33-shots";
            System.IO.Directory.CreateDirectory(dir);
            Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)!.Save($"{dir}/v33-pen-button-3.png");
        }
        Assert.Equal(shown, vm.PenButton3Row != null);
        var badge = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Badge3");
        Assert.Equal(shown, badge.IsVisible);
        vm.SelectPenButton(3);   // V35 #342b: one card, for the button chosen on the pen picture
        for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var cards = view.GetVisualDescendants().OfType<PenSwitchCard>().Where(c => c.IsEffectivelyVisible && c.DataContext is PenSwitchRowViewModel r && r.PenButtonIndex == 3).ToList();
        Assert.Equal(shown ? 1 : 0, cards.Count);
        w.Close();
    }
}
