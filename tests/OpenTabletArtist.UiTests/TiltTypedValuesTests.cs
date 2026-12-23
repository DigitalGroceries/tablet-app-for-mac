using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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

/// <summary>V36 item 48 T3 (the owner's test 23 Dec 2026: "The 3 Tilt sensitivity values can not be added by click and type with the
/// keyboard. Make it possible."): the Tilt sensitivity, Tilt offset and Rotation offset boxes take a typed number.</summary>
public class TiltTypedValuesTests
{
    private static TabletDetailViewModel Vm()
    {
        _ = new ThemeViewModel();
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) }; TestPens.Arm(profile);
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        return new TabletDetailViewModel(profile, settings);
    }

    [AvaloniaFact]
    public void Typed_values_set_the_sliders_clamped_with_a_point_or_comma_and_a_unit()
    {
        var vm = Vm();
        vm.TiltSensitivityText = "150"; Assert.Equal(150, vm.TiltSensitivityPercent);
        vm.TiltSensitivityText = "80%"; Assert.Equal(80, vm.TiltSensitivityPercent);
        vm.TiltSensitivityText = "999"; Assert.Equal(200, vm.TiltSensitivityPercent);
        vm.TiltOffsetText = "12,4°"; Assert.Equal(12, vm.TiltOffsetDegrees);
        vm.TiltOffsetText = "90"; Assert.Equal(60, vm.TiltOffsetDegrees);
        vm.RotationOffsetText = "-45°"; Assert.Equal(-45, vm.RotationOffsetDegrees);
        vm.RotationOffsetText = "-500"; Assert.Equal(-180, vm.RotationOffsetDegrees);
        vm.RotationOffsetText = "abc"; Assert.Equal(-180, vm.RotationOffsetDegrees);   // not a number: the old value stays
        Assert.Equal("-180°", vm.RotationOffsetText);
    }

    [AvaloniaTheory]
    [InlineData("TiltSensitivityBox", "120", "120%")]
    [InlineData("TiltOffsetBox", "20", "20°")]
    [InlineData("RotationOffsetBox", "90", "90°")]
    public void Each_box_can_be_clicked_typed_and_applied_with_Return(string box, string typed, string shown)
    {
        var vm = Vm();
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 900 }; w.Show();
        view.FindControl<RadioButton>("TiltTab")!.IsChecked = true; Dispatcher.UIThread.RunJobs();
        var tb = view.FindControl<TextBox>(box)!;
        Assert.False(tb.IsReadOnly);
        Assert.True(tb.Focusable);
        tb.Focus(); tb.Text = typed;
        w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); Dispatcher.UIThread.RunJobs();
        Assert.Equal(shown, tb.Text);
        Assert.Equal(shown, box switch { "TiltSensitivityBox" => vm.TiltSensitivityText, "TiltOffsetBox" => vm.TiltOffsetText, _ => vm.RotationOffsetText });
        w.Close();
    }
}
