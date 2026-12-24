using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Newtonsoft.Json.Linq;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V33 #267 / #273 (Digital Groceries, 2 Dec 2026: "you forgot to change the overhead tab/button name from TouchRing to Dial when a
/// tablet with Dial is connected"): the Dial page as the app shows it for a 2025 Intuos Pro, with the tablet's REAL driver file attached
/// (the earlier mockup had none, so the tab fell back to "Touch Ring"). Output: v33-dial-real.png.</summary>
public class V33DialShots
{
    static string Dir => Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-33-shots";

    private sealed class Device : IDeviceData
    {
        public JToken? Tablets { get; init; }
        public IReadOnlyList<DetectedTablet> DetectedTablets => new List<DetectedTablet>();
        public string? ActiveTabletName => null;
        public void SetActiveTablet(string? name) { }
        public bool HasTablet => true;
        public string TabletName => "";
        public string TabletArea => "";
        public string TabletPressure => "";
        public string TabletButtons => "";
        public IReadOnlyList<ProfileItem> Profiles => new List<ProfileItem>();
        public string OutputMode => "";
        public bool HasWindowsInk => false;
        public string PresetDirectory => "";
        public string PluginDirectory => "";
        public string ConfigurationDirectory => "";
        public (float Width, float Height)? GetTabletDigitizer(string tabletName) => null;
        public TabletDigitizerSpec? GetDigitizerSpec(string tabletName) => null;
        public event Action? DataLoaded { add { } remove { } }
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
    }

    static JObject Config(string model)
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "OpenTabletArtist", "AppTray.cs"))) d = d.Parent;
        return JObject.Parse(File.ReadAllText(Path.Combine(d!.FullName, "external", "OpenTabletDriver", "OpenTabletDriver.Configurations", "Configurations", "Wacom", model + ".json")));
    }

    [AvaloniaFact]
    public void Dial_page_of_the_2025_Intuos_Pro()
    {
        Directory.CreateDirectory(Dir);
        _ = new ThemeViewModel();
        var config = Config("PTK-670");
        string name = config["Name"]!.ToString();
        var profile = new Profile { Tablet = name, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.AuxButtons = new PluginSettingStoreCollection();
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var device = new Device { Tablets = new JArray { new JObject { ["Properties"] = config } } };
        var vm = new TabletDetailViewModel(profile, settings, tabletDigitizer: null, deviceData: device,
            applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live));
        vm.PenButton1Row = new PenSwitchRowViewModel(PenSwitchKind.PenButton, 1, null, false, (_, _, _) => Task.CompletedTask);
        vm.PenButton2Row = new PenSwitchRowViewModel(PenSwitchKind.PenButton, 2, null, false, (_, _, _) => Task.CompletedTask);
        ButtonBinding Row(string l) => new(0, AuxBinding.Unbound, isOtherBinding: false, otherLabel: "", canEdit: true, applyBinding: null, label: l);
        WheelEditor Dial(int i) => new(i, TabletDetailViewModel.DialTitle(i, 2), true, Row("Clockwise"), Row("Anticlockwise"), new List<ButtonBinding>(), 15, 15, 15, null)
            { RingModes = new RingModesEditor(i, RingModeBinding.Defaults, false, false, true, null, null, _ => Task.CompletedTask), IsDial = true };
        vm.Wheels = new List<WheelEditor> { Dial(0), Dial(1) };
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 900 }; w.Show();
        view.FindControl<RadioButton>("WheelsTab")!.IsChecked = true;
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.Equal("Dial", view.FindControl<RadioButton>("WheelsTab")!.Content?.ToString());
        Assert.Equal("Dials", vm.WheelEnableLabel);
        w.CaptureRenderedFrame()!.Save($"{Dir}/v33-dial-real.png");
        w.Close();
    }

    /// <summary>V33 #267 step 5 (Wacom User Help PTK670: "Dial toggle" on the centre ExpressKey next to the dial): a 2025 Intuos Pro nobody set up
    /// gets the four modes on each dial, with key 5 toggling Dial 1 and key 10 toggling Dial 2; the Dial page names that key, and the key's editor
    /// offers Dial toggle.</summary>
    [AvaloniaFact]
    public async Task Each_dial_gets_its_modes_and_its_toggle_key()
    {
        _ = new ThemeViewModel();
        var config = Config("PTK-670");
        string name = config["Name"]!.ToString() + " dial-toggle-" + Guid.NewGuid().ToString("N")[..6];
        config["Name"] = name;
        var profile = new Profile { Tablet = name, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.AuxButtons = new PluginSettingStoreCollection(Enumerable.Repeat((PluginSettingStore)null!, 10));
        profile.BindingSettings.WheelBindings = new List<WheelBindingSettings>
            { new() { WheelButtons = new PluginSettingStoreCollection() }, new() { WheelButtons = new PluginSettingStoreCollection() } };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var device = new Device { Tablets = new JArray { new JObject { ["Properties"] = config } } };
        AuxBinding? offered = null;
        var vm = new TabletDetailViewModel(profile, settings, tabletDigitizer: null, deviceData: device,
            applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live),
            editBinding: (b, _) => { offered = BindingEditorContext.WheelToggle; return Task.FromResult<AuxBinding?>(null); });
        for (int i = 0; i < 20; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }
        Assert.Equal("ExpressKey 5", vm.Wheels[0].RingModes!.CentreLabel);
        Assert.Equal("ExpressKey 10", vm.Wheels[1].RingModes!.CentreLabel);
        Assert.Empty(vm.Wheels[0].Buttons);                             // no "Centre button" row for a dial
        Assert.Equal(RingModeBinding.NextTypeName, profile.BindingSettings.AuxButtons[4]?.Path);
        Assert.Equal(1, RingModeBinding.WheelOf(profile.BindingSettings.AuxButtons[9]!));
        Assert.Equal(RingModeBinding.TurnTypeName, profile.BindingSettings.WheelBindings[1].ClockwiseRotation?.Path);
        Assert.Equal("Dial 1 toggle", vm.AuxButtons[4].Summary);
        Assert.Equal("Dial 2 toggle", vm.AuxButtons[9].Summary);
        Assert.Null(profile.BindingSettings.AuxButtons[3]);              // other keys untouched
        await vm.AuxButtons[9].EditCommand.ExecuteAsync(null);
        Assert.Equal(AuxBinding.DialToggle(1), offered);                 // the editor of key 10 offers Dial 2 toggle

        // Pictures: the Dial page (its key named where a ring's centre button is) and key 10's editor on its Dial tab.
        Directory.CreateDirectory(Dir);
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1500 }; w.Show();
        view.FindControl<RadioButton>("WheelsTab")!.IsChecked = true;
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        w.CaptureRenderedFrame()!.Save($"{Dir}/v33-dial-toggle-page.png");
        w.Close();
        using (BindingEditorContext.WheelToggleScope(AuxBinding.DialToggle(1)))
        {
            var evm = new BindingEditorViewModel(AuxBinding.DialToggle(1), "ExpressKey 10");
            Assert.True(evm.ShowDialTab);
            Assert.True(evm.IsDialTab);
            Assert.True(evm.CanSave);
            var d = new BindingEditorDialog(evm) { Width = 900, Height = 600 }; d.Show();
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); d.UpdateLayout(); }
            Assert.Equal("Dial 2 toggle", d.FindControl<TextBlock>("DialToggleChoice")!.Text);
            d.CaptureRenderedFrame()!.Save($"{Dir}/v33-dial-toggle-editor.png");
            d.Close();
        }
        Assert.False(new BindingEditorViewModel(AuxBinding.Unbound, "ExpressKey 3").ShowDialTab);   // other keys: no Dial tab
    }

    /// <summary>V33 #273 (Digital Groceries, 2 Dec 2026: "touch rings, dials or strips, they should all use the same style menu and functions"): an
    /// Intuos3 (real PTZ-630 driver file) shows each strip's four modes with Up / Down, a strip with plain keys keeps them as mode 1, and the key
    /// chosen under "Switch modes with" toggles that strip's modes.</summary>
    [AvaloniaFact]
    public async Task Each_strip_gets_the_modes_and_a_key_of_your_choice()
    {
        _ = new ThemeViewModel();
        var config = Config("PTZ-630");
        string name = config["Name"]!.ToString() + " strip-" + Guid.NewGuid().ToString("N")[..6];
        config["Name"] = name;
        var profile = new Profile { Tablet = name, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.AuxButtons = new PluginSettingStoreCollection(Enumerable.Repeat((PluginSettingStore)null!, 8));
        var up = AuxKeyBinding.MakeBinding(new AuxCombo(false, false, false, "Up"))!;
        var down = AuxKeyBinding.MakeBinding(new AuxCombo(false, false, false, "Down"))!;
        profile.BindingSettings.AuxButtons[2] = AuxKeyBinding.MakeBinding(new AuxCombo(true, false, false, "Z"))!;
        profile.BindingSettings.WheelBindings = new List<WheelBindingSettings>
        {
            new() { WheelButtons = new PluginSettingStoreCollection(), CounterClockwiseRotation = up, ClockwiseRotation = down },
            new() { WheelButtons = new PluginSettingStoreCollection() },
        };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var device = new Device { Tablets = new JArray { new JObject { ["Properties"] = config } } };
        var vm = new TabletDetailViewModel(profile, settings, tabletDigitizer: null, deviceData: device,
            applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live));
        for (int i = 0; i < 20; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }

        var left = vm.Wheels[0].RingModes!;
        Assert.True(left.IsOn);                                          // the same modes page as a ring
        Assert.True(left.IsStrip);
        Assert.Equal("Down", left.Rows[0].Clockwise.Label);
        Assert.Equal("Up", left.Rows[0].CounterClockwise.Label);
        Assert.Equal("Up", AuxKeyBinding.Describe(new AuxBinding(AuxKind.Keyboard, left.Rows[0].ToMode().CounterClockwise, AuxKeyBinding.None, AuxKeyBinding.None)));
        Assert.Equal(RingModeBinding.TurnTypeName, profile.BindingSettings.WheelBindings[0].CounterClockwiseRotation?.Path);   // plain keys became mode 1
        Assert.Equal("No key", left.ToggleKeyChoices![0]);
        Assert.Equal(OperatingSystem.IsMacOS() ? "ExpressKey 3 - ⌃Z" : "ExpressKey 3 - Ctrl + Z", left.ToggleKeyChoices[3]);   // Mac key signs on a Mac (as ButtonBindingTests)
        Assert.Equal(0, left.ToggleKeyIndex);
        Assert.Contains("No key switches the strip's modes", left.Summary);
        Assert.Null(profile.BindingSettings.WheelBindings[1].ClockwiseRotation);   // a strip nobody set up stays doing nothing

        left.ToggleKeyIndex = 3;                                         // ExpressKey 3
        for (int i = 0; i < 20; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }
        Assert.Equal(RingModeBinding.NextTypeName, profile.BindingSettings.AuxButtons[2]?.Path);
        Assert.Equal(0, RingModeBinding.WheelOf(profile.BindingSettings.AuxButtons[2]!));
        Assert.Equal("Left Touch Strip toggle", vm.AuxButtons[2].Summary);
        Assert.Equal(3, vm.Wheels[0].RingModes!.ToggleKeyIndex);
        Assert.Equal("ExpressKey 3", vm.Wheels[0].RingModes!.ToggleKeyName);

        Directory.CreateDirectory(Dir);
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1500 }; w.Show();
        view.FindControl<RadioButton>("WheelsTab")!.IsChecked = true;
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.Equal("Touch Strip", view.FindControl<RadioButton>("WheelsTab")!.Content?.ToString());
        w.CaptureRenderedFrame()!.Save($"{Dir}/v33-strip-modes.png");
        w.Close();

        await vm.Wheels[0].RingModes!.SetToggleKey!(null);              // No key: the key is cleared, the strip back on mode 1
        Assert.Null(profile.BindingSettings.AuxButtons[2]);
        Assert.Equal(0, vm.Wheels[0].RingModes!.ToggleKeyIndex);
    }

    /// <summary>V33 #259 (issue #128, Zsolt's Cintiq 27QHD with an ExpressKey Remote): with the remote in the 27QHD's driver file, the page shows
    /// 17 ExpressKeys and a Touch Ring tab whose ring has its centre button (key A of the remote).</summary>
    [AvaloniaFact]
    public async Task The_Cintiq_27QHD_shows_the_remote_keys_and_ring()
    {
        _ = new ThemeViewModel();
        var config = Config("DTH-2700");
        string name = config["Name"]!.ToString() + " ekr-" + Guid.NewGuid().ToString("N")[..6];
        config["Name"] = name;
        var profile = new Profile { Tablet = name, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.AuxButtons = new PluginSettingStoreCollection(Enumerable.Repeat((PluginSettingStore)null!, 17));
        profile.BindingSettings.WheelBindings = new List<WheelBindingSettings>
            { new() { WheelButtons = new PluginSettingStoreCollection(new[] { (PluginSettingStore)null! }) } };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var device = new Device { Tablets = new JArray { new JObject { ["Properties"] = config } } };
        var vm = new TabletDetailViewModel(profile, settings, tabletDigitizer: null, deviceData: device,
            applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live));
        for (int i = 0; i < 20; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }
        Assert.Equal(17, vm.AuxButtons.Count);
        Assert.Single(vm.Wheels);
        Assert.False(vm.Wheels[0].IsDial);
        Assert.False(vm.Wheels[0].IsStrip);
        Assert.True(vm.Wheels[0].RingModes!.IsOn);                       // an unset ring gets the four modes, centre button switching
        Assert.Equal("Centre button", vm.Wheels[0].RingModes!.CentreLabel);
        Assert.Equal(RingModeBinding.NextTypeName, profile.BindingSettings.WheelBindings[0].WheelButtons[0]?.Path);

        Directory.CreateDirectory(Dir);
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1300 }; w.Show();
        view.FindControl<RadioButton>("WheelsTab")!.IsChecked = true;
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.Equal("Touch Ring", view.FindControl<RadioButton>("WheelsTab")!.Content?.ToString());
        w.CaptureRenderedFrame()!.Save($"{Dir}/v33-ekr-ring.png");
        view.FindControl<RadioButton>("ButtonsTab")!.IsChecked = true;
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        w.CaptureRenderedFrame()!.Save($"{Dir}/v33-ekr-keys.png");
        w.Close();
    }
}
