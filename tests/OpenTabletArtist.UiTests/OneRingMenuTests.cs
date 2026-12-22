using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Controls;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V29 #158 (Digital Groceries 20 Nov): one Touch Ring switch and one menu on the page: no "Touch Ring modes" switch, no plain rows, no
/// "On" tick box per mode; the centre button has its own menu; a ring that used the plain rows opens as mode 1.</summary>
public class OneRingMenuTests
{
    private static AuxCombo K(string key, bool cmd = false) => new(false, false, false, key, cmd);

    private static async Task PumpUntil(Func<bool> condition, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? what = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, $"UI did not settle: still false after the wait: {what}"   /* V36 item 44d: say which condition */);
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
        Dispatcher.UIThread.RunJobs();
    }

    private static (TabletDetailViewModel Vm, TabletDetailView View, Window Window, Profile Profile) Open(WheelBindingSettings ring)
    {
        _ = new ThemeViewModel();
        var profile = new Profile { Tablet = "One ring menu " + Guid.NewGuid().ToString("N")[..8],
            OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.WheelBindings = new List<WheelBindingSettings> { ring };
        var settings = new Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live));
        var view = new TabletDetailView { DataContext = vm };
        var window = new Window { Content = view, Width = 1200, Height = 1100 };
        window.Show();
        view.FindControl<RadioButton>("WheelsTab")!.IsChecked = true;
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
        return (vm, view, window, profile);
    }

    private static T? Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name);

    [AvaloniaFact]
    public async Task APlainRing_OpensAsModeOne_DoingTheSame_WithTheCentreMenuAndNoModesSwitch()
    {
        var ring = new WheelBindingSettings
        {
            ClockwiseRotation = AuxKeyBinding.MakeBinding(K("Equal", cmd: true)),
            CounterClockwiseRotation = AuxKeyBinding.MakeBinding(K("Minus", cmd: true)),
            WheelButtons = new PluginSettingStoreCollection(new[] { AuxKeyBinding.MakeBinding(K("D1"))! }),
            ClockwiseActivationThreshold = 5, CounterClockwiseActivationThreshold = 5,
        };
        var (vm, view, window, profile) = Open(ring);
        try
        {
            var w = profile.BindingSettings.WheelBindings[0];
            await PumpUntil(() => RingModeBinding.IsActive(w) && vm.Wheels.Count == 1 && vm.Wheels[0].RingModes?.IsOn == true);
            Assert.Equal("Equal", RingModeBinding.Read(w)[0].Clockwise.Key);          // mode 1 = the plain keys
            Assert.Equal("D1", RingModeBinding.ReadCentre(w).Binding.Combo.Key);      // the centre button kept its key
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

            Assert.Null(Named<ToggleSwitch>(view, "RingModesSwitch"));                // no Touch Ring modes switch
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<CheckBox>(), c => (c.Content as string) == "On");   // no On tick box
            var centre = Named<ComboBox>(view, "RingCentreBox");
            Assert.NotNull(centre);
            Assert.True(centre!.IsEffectivelyVisible);
            Assert.Equal(RingModesEditor.CentreKeysIndex, centre.SelectedIndex);
            var keys = Named<KeyCaptureBox>(view, "RingCentreKeys");
            Assert.True(keys!.IsEffectivelyVisible);
            Assert.False(string.IsNullOrEmpty(keys.Text));
            Assert.Contains("mode 1", Named<TextBlock>(view, "RingModesSummary")!.Text);
            // the modes' own shortcut boxes, in place of a window
            Assert.NotEmpty(view.GetVisualDescendants().OfType<KeyCaptureBox>().Where(b => b.Name != "RingCentreKeys" && b.IsEffectivelyVisible));
        }
        finally { window.Close(); }
    }

    /// <summary>V29 #190 (agent K's PTH-460, 23 Nov 2026): his settings file showed a ring with nothing on its turns or its
    /// centre button and no saved modes, so the centre button did nothing. Such a ring now gets the four factory modes once,
    /// with the centre button switching them.</summary>
    [AvaloniaFact]
    public async Task ARingNobodySetUp_GetsTheFactoryModes_WithTheCentreButtonSwitchingThem()
    {
        var ring = new WheelBindingSettings
        {
            WheelButtons = new PluginSettingStoreCollection(new PluginSettingStore?[] { null }),
            ClockwiseActivationThreshold = 5, CounterClockwiseActivationThreshold = 5,
        };
        var (vm, view, window, profile) = Open(ring);
        try
        {
            var w = profile.BindingSettings.WheelBindings[0];
            await PumpUntil(() => RingModeBinding.IsActive(w) && RingModeBinding.CentreIsNext(w));
            Assert.Equal(RingModeBinding.Defaults[0].Clockwise, RingModeBinding.Read(w)[0].Clockwise);   // mode 1 = Rotate
            Assert.Equal(4, RingModeBinding.ActiveModes(RingModeBinding.Read(w)).Count());
            Assert.False(string.IsNullOrEmpty(Services.AppSettings.Get($"RingModes:{profile.Tablet}:0")));
        }
        finally { window.Close(); }
    }

    /// <summary>V29 #190: a ring the user set to do nothing (saved modes, centre Do nothing) is left alone.</summary>
    [AvaloniaFact]
    public async Task ARingTheUserSetToNothing_IsLeftAlone()
    {
        var ring = new WheelBindingSettings
        {
            WheelButtons = new PluginSettingStoreCollection(new PluginSettingStore?[] { null }),
            ClockwiseActivationThreshold = 5, CounterClockwiseActivationThreshold = 5,
        };
        var tablet = "One ring menu " + Guid.NewGuid().ToString("N")[..8];
        var saved = RingModeBinding.Serialize(RingModeBinding.Defaults.Select(m => m with { Enabled = false }));
        Services.AppSettings.Set($"RingModes:{tablet}:0", saved);
        _ = new ThemeViewModel();
        var profile = new Profile { Tablet = tablet, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.WheelBindings = new List<WheelBindingSettings> { ring };
        var settings = new Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live));
        var view = new TabletDetailView { DataContext = vm };
        var window = new Window { Content = view, Width = 1200, Height = 1100 };
        window.Show();
        try
        {
            view.FindControl<RadioButton>("WheelsTab")!.IsChecked = true;
            for (int i = 0; i < 20; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); await Task.Delay(5, TestContext.Current.CancellationToken); }
            var w = profile.BindingSettings.WheelBindings[0];
            Assert.False(RingModeBinding.IsActive(w));
            Assert.False(RingModeBinding.CentreIsNext(w));
            Assert.Equal(saved, Services.AppSettings.Get($"RingModes:{tablet}:0"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task PickingNextMode_InTheCentreMenu_SwitchesTheModes()
    {
        var ring = new WheelBindingSettings
        {
            WheelButtons = new PluginSettingStoreCollection(new[] { (PluginSettingStore)null! }),
            ClockwiseActivationThreshold = 5, CounterClockwiseActivationThreshold = 5,
        };
        RingModeBinding.ApplyLayout(ring, RingModeBinding.Defaults, RingCentre.Nothing);   // mode 1 only, centre does nothing
        var (vm, view, window, profile) = Open(ring);
        try
        {
            var editor = vm.Wheels[0].RingModes!;
            Assert.Equal(RingModesEditor.CentreNothingIndex, editor.CentreIndex);
            Assert.False(editor.Rows[1].IsReachable);
            editor.CentreIndex = RingModesEditor.CentreNextIndex;
            var w = profile.BindingSettings.WheelBindings[0];
            await PumpUntil(() => RingModeBinding.CentreIsNext(w));
            Assert.Equal(4, RingModeBinding.Read(w).Count);
        }
        finally { window.Close(); }
    }
}
