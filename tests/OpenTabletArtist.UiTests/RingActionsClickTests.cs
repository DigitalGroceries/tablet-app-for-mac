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
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 #303 fix (Digital Groceries' build 5 test, 3 Dec 2026: "When clicked the button shows a hairline thin something next to it
/// on the left but no menu"): clicking a ring mode's or the centre button's actions button opens a real menu.</summary>
public class RingActionsClickTests
{
    static (Window W, TabletDetailView View, TabletDetailViewModel Vm) Page(string bundle, string app)
    {
        _ = new ThemeViewModel();
        var tablet = "Wacom Intuos4 PTK-440 rc" + System.Guid.NewGuid().ToString("N")[..6];
        var ring = new WheelBindingSettings
        {
            WheelButtons = new PluginSettingStoreCollection(new[] { (PluginSettingStore)null! }),
            ClockwiseActivationThreshold = 5, CounterClockwiseActivationThreshold = 5,
        };
        RingModeBinding.ApplyLayout(ring, RingModeBinding.Defaults, RingCentre.Next);
        var profile = new Profile { Tablet = tablet, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.WheelBindings = new List<WheelBindingSettings> { ring };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        OpenTabletArtist.Services.PerAppBindingStore.Add(tablet, bundle, app, "", profile.BindingSettings);
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live));
        vm.SelectedAppBundleId = bundle;
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1300, Height = 1250 }; w.Show();
        view.FindControl<RadioButton>("WheelsTab")!.IsChecked = true;
        Settle(w);
        return (w, view, vm);
    }

    static void Settle(Window w) { for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }

    static void Click(Window w, Button b)
    {
        var p = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left);
        Settle(w);
    }

    [AvaloniaTheory]
    [InlineData("com.apple.logic10", "Logic Pro", "RingModeActionsButton")]
    [InlineData("com.apple.logic10", "Logic Pro", "RingCentreActionsButton")]
    [InlineData("com.adobe.Photoshop", "Adobe Photoshop 2025", "RingModeActionsButton")]
    [InlineData("com.adobe.Photoshop", "Adobe Photoshop 2025", "RingCentreActionsButton")]
    // "make the toggle bubbles clickable just like the ExpressKeys buttons are": a mode's number circle opens the same menu.
    [InlineData("com.apple.logic10", "Logic Pro", "RingBadgeButton")]
    [InlineData("com.adobe.Photoshop", "Adobe Photoshop 2025", "RingBadgeButton")]
    public void Clicking_the_actions_button_opens_a_menu_with_items(string bundle, string app, string button)
    {
        var (w, view, _) = Page(bundle, app);
        var b = view.GetVisualDescendants().OfType<Button>().First(x => x.Name == button && x.IsEffectivelyVisible);
        Click(w, b);
        var menu = Assert.IsType<MenuFlyout>(RingActionMenu.LastOpened);
        Assert.True(menu.IsOpen, "menu not open");
        Assert.True(menu.Items.Count > 2, $"only {menu.Items.Count} items");
        var child = menu.Popup.Child!;
        var shown = child.GetVisualDescendants().OfType<MenuItem>().Count(m => m.IsEffectivelyVisible);
        Assert.True(child.Bounds.Width > 100 && child.Bounds.Height > 40 && shown > 2,
            $"{app} {button}: presenter {child.Bounds}, {shown} items shown of {menu.Items.Count}");
        w.Close();
    }

    [AvaloniaFact]
    public void With_no_application_chosen_the_circles_take_no_clicks()
    {
        _ = new ThemeViewModel();
        var (w, view, vm) = Page("com.adobe.Photoshop", "Adobe Photoshop 2025");
        vm.SelectedAppBundleId = null;
        Settle(w);
        var circles = view.GetVisualDescendants().OfType<Button>().Where(x => x.Name == "RingBadgeButton").ToList();
        Assert.Equal(4, circles.Count);
        Assert.All(circles, c => Assert.False(c.IsHitTestVisible));
        w.Close();
    }
}
