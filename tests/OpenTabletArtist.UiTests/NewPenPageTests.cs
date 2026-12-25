using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Controls;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V36 item 57: the owner's new Pen page (his mockup of 24 Dec 2026, pictures pen-page-v15 / eraser-menu-v6; "Build that app").</summary>
public class NewPenPageTests
{
    static (TabletDetailViewModel Vm, TabletDetailView View, Window W) Open(int buttons = 2, string? app = null)
    {
        _ = new ThemeViewModel();
        var tablet = "Wacom Intuos4 PTK-440 n" + System.Guid.NewGuid().ToString("N")[..6];
        var profile = new Profile { Tablet = tablet, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.TipButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Tip);
        profile.BindingSettings.EraserButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Eraser);
        profile.BindingSettings.PenButtons = new PluginSettingStoreCollection();
        for (int i = 1; i <= buttons; i++) profile.BindingSettings.PenButtons.Add(PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.PenButton, i));
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        if (app != null) PerAppBindingStore.Add(tablet, app, "Adobe Photoshop 2025", "", profile.BindingSettings);
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live),
            editBinding: (b, _) => Task.FromResult<AuxBinding?>(b));
        if (app != null) vm.SelectedAppBundleId = app;
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1150 }; w.Show();
        view.FindControl<RadioButton>("PenTab")?.SetCurrentValue(RadioButton.IsCheckedProperty, true);
        Settle(w);
        vm.SelectPenButton(1); Settle(w);
        return (vm, view, w);
    }

    static void Settle(Window w) { for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }

    static T Named<T>(TabletDetailView v, string name) where T : Control =>
        v.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    static string[] Names(MenuFlyout m) => m.Items.Select(i => i is Separator ? "-" : ((MenuItem)i!).Name ?? "?").ToArray();

    [AvaloniaFact]
    public void The_page_has_the_owners_layout_and_no_eraser_switch_or_default_box()
    {
        var (_, view, w) = Open();
        Assert.True(Named<ScrollViewer>(view, "PenV2Scroll").IsEffectivelyVisible);
        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("CLICK TO CHANGE ANYTHING", texts);
        Assert.Contains("Pressure smoothing", texts);
        Assert.Contains("Evens out sudden jumps", texts);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Control>(), c => c.Name is "PenV2EraserSwitch" or "PenV2EraserBox");
        w.Close();
    }

    [AvaloniaFact]
    public async Task Clicking_the_Eraser_opens_the_ExpressKeys_menu_and_its_Turn_off_turns_the_eraser_off_and_on()
    {
        using var mac = UiPlatform.PretendMac();
        var (vm, view, w) = Open(app: "com.adobe.Photoshop");
        var menu = PenActionMenu.OpenAt(Named<Border>(view, "PenV2Eraser"), vm.PenEraserRow!, PenPress.Main);
        Settle(w);
        Assert.Equal(new[] { "KeyActionsFind", "KeyActionsMenu", "-", PenActionMenu.EditName, PenActionMenu.ClearName, PenActionMenu.ToggleName }, Names(menu));
        var toggle = (MenuItem)menu.Items[5]!;
        Assert.True(toggle.IsEnabled);
        Assert.Equal("Turn off", toggle.Header);
        Assert.False(vm.DisableEraser);
        await vm.PenEraserRow!.TogglePress(PenPress.Main); Settle(w);
        Assert.True(vm.DisableEraser);
        Assert.Equal("Turn on", vm.PenEraserRow.ToggleHeader(PenPress.Main));
        await vm.PenEraserRow.TogglePress(PenPress.Main); Settle(w);
        Assert.False(vm.DisableEraser);
        menu.Hide(); w.Close();
    }

    [AvaloniaFact]
    public void The_Pressure_switch_turns_pressure_sensitivity_off_and_on()
    {
        var (vm, view, w) = Open();
        var sw = Named<ToggleSwitch>(view, "PenV2PressureToggle");
        Assert.True(sw.IsChecked);
        sw.IsChecked = false; Settle(w);
        Assert.True(vm.DisablePressure);
        vm.DisablePressure = false; Settle(w);
        Assert.True(sw.IsChecked);
        w.Close();
    }

    [AvaloniaFact]
    public void The_palette_radial_switch_swaps_the_wheel()
    {
        var (vm, view, w) = Open();
        Assert.False(vm.PenWheelShowsRadial);
        Assert.True(view.GetVisualDescendants().OfType<ColourPaletteWheel>().First(c => c.FindAncestorOfType<Button>()?.Name == "PenV2WheelButton").IsVisible);
        Named<ToggleSwitch>(view, "PenV2WheelSwitch").IsChecked = true; Settle(w);
        Assert.True(vm.PenWheelShowsRadial);
        Assert.True(view.GetVisualDescendants().OfType<RadialMenuPie>().Any(p => p.IsEffectivelyVisible && p.FindAncestorOfType<Button>()?.Name == "PenV2WheelButton"));
        w.Close();
    }

    // V36 item 76 (the owner, 24 Dec 2026: "Let them have the option to make it transparent too"): with the switch on Colour palette the
    // Transparency slider and box edit the palette's own transparency; on Radial menu they edit the menu's. Neither touches the other.
    [AvaloniaFact]
    public void The_Transparency_slider_follows_the_palette_radial_switch()
    {
        var (vm, view, w) = Open();
        var preview = vm.RadialPreview!;
        Assert.False(vm.PenWheelShowsRadial);
        Assert.Equal(0, preview.PaletteTransparency);                      // solid until the user chooses otherwise
        int menus = preview.Transparency;
        var pSlider = Named<Slider>(view, "PenV2PaletteTransparency"); var mSlider = Named<Slider>(view, "PenV2MenuTransparency");
        var pBox = Named<TextBox>(view, "PenV2PaletteTransparencyBox"); var mBox = Named<TextBox>(view, "PenV2MenuTransparencyBox");
        Assert.True(pSlider.IsEffectivelyVisible && pBox.IsEffectivelyVisible, "the palette's Transparency slider and box are not shown with the switch on Colour palette");
        Assert.False(mSlider.IsEffectivelyVisible || mBox.IsEffectivelyVisible);
        var paletteSliderAt = pSlider.Bounds; var paletteBoxAt = pBox.Bounds;
        pSlider.Value = 30; Settle(w);
        Assert.Equal(30, preview.PaletteTransparency);
        Assert.Equal("30", pBox.Text);
        Assert.Equal(menus, preview.Transparency);                           // the menu's is untouched
        var wheel = view.GetVisualDescendants().OfType<ColourPaletteWheel>().First(c => c.FindAncestorOfType<Button>()?.Name == "PenV2WheelButton");
        Assert.Equal(RadialMenuDef.OpacityFor(30), wheel.Opacity, 3);       // the picture shows what you will get
        Assert.Contains("\"paletteTransparency\":30", preview.CurrentJson().Replace(" ", ""));

        Named<ToggleSwitch>(view, "PenV2WheelSwitch").IsChecked = true; Settle(w);
        Assert.True(mSlider.IsEffectivelyVisible && mBox.IsEffectivelyVisible);
        Assert.False(pSlider.IsEffectivelyVisible || pBox.IsEffectivelyVisible);
        Assert.Equal(paletteSliderAt, mSlider.Bounds);                       // the same place and size: one row, two settings
        Assert.Equal(paletteBoxAt, mBox.Bounds);
        mSlider.Value = 10; Settle(w);
        Assert.Equal(10, preview.Transparency);
        Assert.Equal(30, preview.PaletteTransparency);                       // the palette's is untouched
        w.Close();
    }

    [AvaloniaFact]
    public void The_four_slider_rows_are_one_control_with_the_same_edges()
    {
        var (_, view, w) = Open();
        var rows = view.GetVisualDescendants().OfType<SliderLcdRow>().Where(r => r.IsEffectivelyVisible).ToList();
        Assert.Equal(4, rows.Count);
        var root = Named<Grid>(view, "PenV2Root");
        var edges = rows.Select(r => (r.Slider.TranslatePoint(new Point(0, 0), root)!.Value.X, r.Slider.Bounds.Width,
            r.Box.TranslatePoint(new Point(0, 0), root)!.Value.X, r.Box.Bounds.Width)).Distinct().ToList();
        Assert.Single(edges);
        w.Close();
    }

    [AvaloniaTheory]
    [InlineData(3, true)]
    [InlineData(2, false)]
    public void Button_3_shows_only_for_a_three_button_pen_and_its_box_shows_it(int buttons, bool shown)
    {
        var (vm, view, w) = Open(buttons);
        Assert.Equal(shown, vm.PenButton3Row != null);
        var badges = view.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "Badge3" && b.FindAncestorOfType<ScrollViewer>()?.Name == "PenV2Scroll").ToList();
        Assert.Single(badges);
        Assert.Equal(shown, badges[0].IsVisible);
        vm.SelectPenButton(3); Settle(w);
        if (shown) Assert.Same(vm.PenButton3Row, Named<StackPanel>(view, "PenV2Presses").DataContext);
        w.Close();
    }

    [AvaloniaFact]
    public void The_live_numbers_show_pressure_from_0_to_100()
    {
        Assert.Equal("0", PressurePreviewPair.Number(0));
        Assert.Equal("80", PressurePreviewPair.Number(0.8));
        Assert.Equal("100", PressurePreviewPair.Number(1.4));
    }
}
