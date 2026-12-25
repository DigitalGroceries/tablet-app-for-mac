using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using OtdInterop;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V36 item 24 (Digital Groceries 21 Dec 2026: "Can we do something similar but better"; built from the owner's own edited picture): the
/// Tilt &amp; Rotation tab follows the real pen: direction, tilt, rotation (Art Pen only) and the raw pressure level in the LCD boxes, and the 3D pen gets
/// the same values.</summary>
public class TiltTabTests
{
    internal static void Feed(TabletDetailViewModel vm, PenSample s) =>
        typeof(TabletDetailViewModel).GetMethod("OnPenSample", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(vm, new object[] { s });

    /// <summary>Tilt X/Y for a pen leaning toward <paramref name="azDeg"/> at <paramref name="altDeg"/> above the tablet (the inverse of TiltMath).</summary>
    internal static (double X, double Y) TiltFor(double azDeg, double altDeg)
    {
        // pick the X/Y tilt whose azimuth/altitude match, by search (keeps the test independent of the formula's sign conventions)
        (double, double) best = (0, 0); double err = double.MaxValue;
        for (double x = -60; x <= 60; x += 0.5)
            for (double y = -60; y <= 60; y += 0.5)
            {
                double a = DiagnosticsMath.TiltDirectionDegrees(x, y), b = DiagnosticsMath.TiltAltitudeDegrees(x, y);   // the Tilt page's compass (V36 item 67)
                double da = Math.Abs(((a - azDeg) % 360 + 540) % 360 - 180), e = da + Math.Abs(b - altDeg);
                if (e < err) { err = e; best = (x, y); }
            }
        return best;
    }

    [AvaloniaFact]
    public void The_tab_shows_direction_tilt_rotation_and_raw_pressure_from_the_pen()
    {
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        var settings = new Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: s => Task.FromResult(SettingsApplyOutcome.Live),
            refreshAction: () => Task.FromResult<(Settings?, Profile?)>((settings, profile)));
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1000 }; w.Show();
        try
        {
            var tab = view.FindControl<RadioButton>("TiltTab")!;
            Assert.True(tab.IsVisible);
            Assert.Equal("tilt & rotation", tab.Content);
            tab.IsChecked = true;
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            Assert.Equal("0°", view.FindControl<TextBox>("TiltRotationBox")!.Text);   // the owner's mockup v2: "Pens without it show: 0"

            var (tx, ty) = TiltFor(173, 53);
            Feed(vm, new PenSample(100, 100, 1000, 1000, 0.5, tx, ty, 302, true, RawPressure: 3020, HasTilt: true));
            Dispatcher.UIThread.RunJobs();
            var dir = int.Parse(vm.LiveAzimuthText.TrimEnd('°')); var alt = int.Parse(vm.LiveAltitudeText.TrimEnd('°'));
            Assert.InRange(dir, 171, 175); Assert.InRange(alt, 51, 55);
            Assert.Equal("302°", view.FindControl<TextBox>("TiltRotationBox")!.Text);
            Assert.Null(view.FindControl<TextBox>("TiltPressureBox"));   // the owner's mockup v2: no Pressure row
            var pen = view.FindControl<OpenTabletArtist.Controls.PenTilt3D>("PenTilt3DControl")!;
            Assert.True(pen.HasTilt); Assert.InRange(pen.Azimuth, 171, 175); Assert.Equal(302, pen.Rotation);

            // a pen without barrel rotation (Twist 0) shows Rotation: 0°
            Feed(vm, new PenSample(100, 100, 1000, 1000, 0.5, tx, ty, 0, true, RawPressure: 1000, HasTilt: true));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("0°", vm.LiveRotationText);
            Assert.Null(pen.Rotation);
        }
        finally { w.Close(); vm.Dispose(); }
    }
}

/// <summary>V36 item 24 step 2: the left column from the owner's picture: Barrel rotation switch, Tilt sensitivity, Tilt offset with "Use how I hold
/// the pen", Rotation offset. Each is saved to the profile, and the pen picture shows what apps receive.</summary>
public class TiltTabStep2Tests
{
    [AvaloniaFact]
    public async Task The_switch_and_sliders_reach_the_profile_and_the_live_pen()
    {
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)),
            Filters = new PluginSettingStoreCollection() };
        var settings = new Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: s => Task.FromResult(SettingsApplyOutcome.Live),
            refreshAction: () => Task.FromResult<(Settings?, Profile?)>((settings, profile)));
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1000 }; w.Show();
        try
        {
            view.FindControl<RadioButton>("TiltTab")!.IsChecked = true;
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }

            var barrel = view.FindControl<ToggleSwitch>("TiltBarrelSwitch")!;
            Assert.True(barrel.IsVisible); Assert.True(barrel.IsChecked);
            barrel.IsChecked = false;
            for (int i = 0; i < 20 && !profile.BindingSettings.DisableRotation; i++) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); }
            Assert.True(profile.BindingSettings.DisableRotation);

            Assert.Equal("100%", view.FindControl<TextBox>("TiltSensitivityBox")!.Text);
            Assert.Equal("0°", view.FindControl<TextBox>("TiltOffsetBox")!.Text);
            Assert.Equal("0°", view.FindControl<TextBox>("RotationOffsetBox")!.Text);
            var hold = view.FindControl<Button>("TiltUseHoldButton")!;
            Assert.True(hold.IsEnabled);   // V36 item 48 (the owner, 23 Dec 2026: always a bright raised key): usable before any tilt; a press then shows its tooltip

            var (tx, ty) = TiltTabTests.TiltFor(173, 53);
            TiltTabTests.Feed(vm, new PenSample(100, 100, 1000, 1000, 0.5, tx, ty, 302, true, RawPressure: 3020, HasTilt: true));
            Dispatcher.UIThread.RunJobs();
            Assert.True(hold.IsEnabled);
            hold.Command!.Execute(null);
            view.FindControl<Slider>("RotationOffsetSlider")!.Value = 30;
            view.FindControl<Slider>("TiltSensitivitySlider")!.Value = 150;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("150%", view.FindControl<TextBox>("TiltSensitivityBox")!.Text);
            Assert.Equal("30°", view.FindControl<TextBox>("RotationOffsetBox")!.Text);
            Assert.NotEqual("0°", view.FindControl<TextBox>("TiltOffsetBox")!.Text);

            // the same hold now reads as upright. Barrel rotation is still Off from the switch check above,
            // so the rotation readout stays 0° (V36 item 81); turning it back On shows 302 + 30.
            TiltTabTests.Feed(vm, new PenSample(100, 100, 1000, 1000, 0.5, tx, ty, 302, true, RawPressure: 3020, HasTilt: true));
            Dispatcher.UIThread.RunJobs();
            Assert.InRange(int.Parse(vm.LiveAltitudeText.TrimEnd('°')), 88, 90);
            Assert.Equal("0°", view.FindControl<TextBox>("TiltRotationBox")!.Text);

            // saved after the short pause
            TiltShape saved = default;
            for (int i = 0; i < 50; i++)
            {
                await Task.Delay(30); Dispatcher.UIThread.RunJobs();
                saved = OpenTabletArtist.Services.PressureCurveProfile.ReadTiltShape(profile);
                if (Math.Abs(saved.Sensitivity - 1.5) < 1e-6 && saved.RotationOffset == 30) break;
            }
            Assert.Equal(1.5, saved.Sensitivity, 3);
            Assert.Equal(30, saved.RotationOffset);
            Assert.Equal(Math.Round(tx, 1), saved.OffsetX, 1);
            Assert.Equal(Math.Round(ty, 1), saved.OffsetY, 1);

            barrel.IsChecked = true;
            for (int i = 0; i < 20 && profile.BindingSettings.DisableRotation; i++) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); }
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("332°", view.FindControl<TextBox>("TiltRotationBox")!.Text);
        }
        finally { w.Close(); vm.Dispose(); }
    }

    [AvaloniaFact]
    public void Tilt_off_keeps_the_pen_upright_and_stops_the_tilt_readouts_until_it_is_on_again()
    {
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        var settings = new Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: s => Task.FromResult(SettingsApplyOutcome.Live),
            refreshAction: () => Task.FromResult<(Settings?, Profile?)>((settings, profile)));
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1000 }; w.Show();
        try
        {
            view.FindControl<RadioButton>("TiltTab")!.IsChecked = true;
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            var (tx, ty) = TiltTabTests.TiltFor(173, 53);
            TiltTabTests.Feed(vm, new PenSample(100, 100, 1000, 1000, 0.5, tx, ty, 302, true, RawPressure: 3020, HasTilt: true));
            Dispatcher.UIThread.RunJobs();
            Assert.InRange(int.Parse(vm.LiveAltitudeText.TrimEnd('°')), 51, 55);
            var pen = view.FindControl<OpenTabletArtist.Controls.PenTilt3D>("PenTilt3DControl")!;
            Assert.True(pen.HasTilt);

            vm.TiltOn = false;   // switch Off, pen not moving
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.DisableTilt);
            Assert.False(vm.LiveHasTilt);
            Assert.False(pen.HasTilt);
            Assert.Equal(0, vm.LiveAzimuth);
            Assert.Equal(90, vm.LiveAltitude);
            Assert.Equal("—", vm.LiveAzimuthText);
            Assert.Equal("—", vm.LiveAltitudeText);
            Assert.True(pen.ShowPen);

            TiltTabTests.Feed(vm, new PenSample(120, 140, 1000, 1000, 0.5, tx, ty, 302, true, RawPressure: 3020, HasTilt: true));
            Dispatcher.UIThread.RunJobs();
            Assert.False(pen.HasTilt);
            Assert.Equal(90, vm.LiveAltitude);
            Assert.Equal("—", vm.LiveAzimuthText);
            Assert.Equal("—", vm.LiveAltitudeText);
            Assert.True(vm.CanUseMyHold);   // the raw hold is still remembered

            vm.TiltOn = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.LiveHasTilt);
            Assert.InRange(int.Parse(vm.LiveAltitudeText.TrimEnd('°')), 51, 55);
            Assert.InRange(int.Parse(vm.LiveAzimuthText.TrimEnd('°')), 171, 175);
        }
        finally { w.Close(); vm.Dispose(); }
    }

    [AvaloniaFact]
    public void Barrel_rotation_off_keeps_the_rotation_readout_at_zero_until_it_is_on_again()
    {
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        var settings = new Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: s => Task.FromResult(SettingsApplyOutcome.Live),
            refreshAction: () => Task.FromResult<(Settings?, Profile?)>((settings, profile)));
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1000 }; w.Show();
        try
        {
            view.FindControl<RadioButton>("TiltTab")!.IsChecked = true;
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            var (tx, ty) = TiltTabTests.TiltFor(173, 53);
            TiltTabTests.Feed(vm, new PenSample(100, 100, 1000, 1000, 0.5, tx, ty, 302, true, RawPressure: 3020, HasTilt: true));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("302°", vm.LiveRotationText);
            Assert.Equal(302, vm.LiveRotation);

            vm.BarrelRotationOn = false;
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.DisableRotation);
            Assert.Null(vm.LiveRotation);
            Assert.Equal("0°", vm.LiveRotationText);
            Assert.Null(view.FindControl<OpenTabletArtist.Controls.PenTilt3D>("PenTilt3DControl")!.Rotation);

            TiltTabTests.Feed(vm, new PenSample(120, 140, 1000, 1000, 0.5, tx, ty, 210, true, RawPressure: 3020, HasTilt: true));
            Dispatcher.UIThread.RunJobs();
            Assert.Null(vm.LiveRotation);
            Assert.Equal("0°", vm.LiveRotationText);
            Assert.InRange(int.Parse(vm.LiveAltitudeText.TrimEnd('°')), 51, 55);   // tilt itself still follows the pen

            vm.BarrelRotationOn = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("210°", vm.LiveRotationText);
            Assert.Equal(210, vm.LiveRotation);
        }
        finally { w.Close(); vm.Dispose(); }
    }
}
