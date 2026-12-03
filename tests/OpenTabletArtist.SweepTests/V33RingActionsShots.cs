using System.Collections.Generic;
using System.Linq;
using Avalonia.VisualTree;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V29 #158 screenshots: the Touch Ring page with the centre button's menu (Next mode, and a keyboard shortcut that
/// leaves only mode 1). Written to $OTA_SHOTS_DIR (default /workspace/ota-158-shots); run with OTA_APPDATA set to an empty folder.</summary>
/// <summary>V33 #303: the Touch Ring page with Photoshop chosen: each mode's "Photoshop actions…" menu (pairs) and the centre button's.</summary>
public class V33RingActionsShots
{
    static string Dir => System.Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-33-shots";

    [AvaloniaFact]
    public async Task Ring_mode_actions_menu_with_Photoshop()
    {
        _ = new ThemeViewModel();
        var tablet = "Wacom Intuos4 PTK-440 ra" + System.Guid.NewGuid().ToString("N")[..6];
        var ring = new WheelBindingSettings
        {
            WheelButtons = new PluginSettingStoreCollection(new[] { (PluginSettingStore)null! }),
            ClockwiseActivationThreshold = 5, CounterClockwiseActivationThreshold = 5,
        };
        RingModeBinding.ApplyLayout(ring, RingModeBinding.Defaults, RingCentre.Next);
        var profile = new Profile { Tablet = tablet, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.WheelBindings = new List<WheelBindingSettings> { ring };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        OpenTabletArtist.Services.PerAppBindingStore.Add(tablet, "com.adobe.Photoshop", "Adobe Photoshop 2025", "", profile.BindingSettings);
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live));
        vm.SelectedAppBundleId = "com.adobe.Photoshop";
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1300, Height = 1250 }; w.Show();
        view.FindControl<RadioButton>("WheelsTab")!.IsChecked = true;
        for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); await Task.Delay(10); }

        var buttons = view.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "RingModeActionsButton" && b.IsEffectivelyVisible).ToList();
        Assert.Equal(4, buttons.Count);
        Assert.Equal("Photoshop actions…", buttons[0].Content?.ToString());
        var centre = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RingCentreActionsButton");
        Assert.True(centre.IsEffectivelyVisible);

        buttons[2].Flyout!.ShowAt(buttons[2]);
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var menu = (MenuFlyout)buttons[2].Flyout!;
        Assert.Equal("Search tool or action", ((MenuItem)menu.Items[0]!).Header);
        var brush = menu.Items.OfType<MenuItem>().First(m => (string?)m.Header == "Brush and colours");
        brush.IsSubMenuOpen = true;
        for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        System.IO.Directory.CreateDirectory(Dir);
        w.CaptureRenderedFrame()!.Save($"{Dir}/v33-ring-actions.png");
        var size = brush.Items.OfType<MenuItem>().First(m => m.Tag is ActionPair { Name: "Brush Size" });
        size.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); await Task.Delay(10); }
        menu.Hide();
        Assert.Equal("Brush Size", vm.Wheels[0].RingModes!.Rows[2].Name);
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        w.CaptureRenderedFrame()!.Save($"{Dir}/v33-ring-brush-size.png");
        w.Close();
    }
}
