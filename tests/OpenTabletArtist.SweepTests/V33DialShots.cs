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
}
