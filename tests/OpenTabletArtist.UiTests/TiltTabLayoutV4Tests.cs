using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;
using OtdInterop;
using OtdInterop.Tests;
using OpenTabletArtist.Tests;

namespace OpenTabletArtist.UiTests;

/// <summary>V36 item 48 (the owner's picture 23 Dec 2026 20:15, picture v4 approved 21:2x): the Tilt &amp; rotation tab's layout rules.</summary>
public class TiltTabLayoutV4Tests
{
    private static (TabletDetailViewModel, TabletDetailView, Window) Open()
    {
        _ = new ThemeViewModel();
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) }; TestPens.Arm(profile);
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings);
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1000 }; w.Show();
        view.FindControl<RadioButton>("TiltTab")!.IsChecked = true; Dispatcher.UIThread.RunJobs();
        return (vm, view, w);
    }

    [AvaloniaFact]
    public void Note_is_one_line_and_the_hold_button_is_always_usable()
    {
        var (vm, view, w) = Open();
        Assert.Equal("Rotation needs an Art Pen", vm.TiltTabRotationNote);
        var b = view.FindControl<Button>("TiltUseHoldButton")!;
        Assert.True(b.IsEnabled);
        bool asked = false; vm.UseMyHoldNeedsPen += () => asked = true;
        b.Command!.Execute(null); Dispatcher.UIThread.RunJobs();
        Assert.True(asked);   // no tilt yet: the view shows the tooltip instead of doing nothing
        w.Close();
    }

    [AvaloniaFact]
    public void Sliders_are_in_the_owners_order_and_the_drawing_spans_the_pane()
    {
        var (_, view, w) = Open();
        double Top(string n) => view.FindControl<Control>(n)!.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value.Y;
        Assert.True(Top("TiltSensitivityRow") < Top("RotationOffsetRow"));
        Assert.True(Top("RotationOffsetRow") < Top("TiltOffsetRow"));
        Assert.Equal(5, Grid.GetColumnSpan(view.FindControl<Control>("TiltDrawingColumn")!));
        w.Close();
    }

    [AvaloniaFact]
    public void A_wider_window_does_not_pull_the_parts_apart()
    {
        var (_, view, w) = Open();
        double Gap() => view.FindControl<Control>("TiltReadouts")!.TranslatePoint(new Point(0, 0), view)!.Value.X
                      - view.FindControl<Control>("TiltSettingsColumn")!.TranslatePoint(new Point(0, 0), view)!.Value.X;
        double narrow = Gap();
        w.Width = 1600; Dispatcher.UIThread.RunJobs(); w.UpdateLayout();
        Assert.Equal(narrow, Gap(), 1);   // the owner, 22 Dec 2026: anchor all menus together
        w.Close();
    }

    [AvaloniaFact]
    public void A_taller_window_does_not_pull_the_parts_apart()
    {
        var (_, view, w) = Open();
        double Y(string n) => view.FindControl<Control>(n)!.TranslatePoint(new Point(0, 0), view)!.Value.Y;
        double gap = Y("TiltSensitivityRow") - Y("TiltSettingsColumn"), readouts = Y("TiltSensitivityRow") - Y("TiltReadouts");
        w.Height = 1600; Dispatcher.UIThread.RunJobs(); w.UpdateLayout();
        Assert.Equal(gap, Y("TiltSensitivityRow") - Y("TiltSettingsColumn"), 1);   // Grok Bot's review of item 52: vertical anchoring too
        Assert.Equal(readouts, Y("TiltSensitivityRow") - Y("TiltReadouts"), 1);
        w.Close();
    }
}
