using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 83: on a 2025 Intuos Pro, choosing an application (Adobe Photoshop) dropped the Dial tab's four modes
/// and showed the raw RingModeTurnBinding rows. An application's table is deserialized again on every read, so the
/// dial view (the toggle ExpressKey standing in for a ring's centre button) was skipped by a reference check.</summary>
public class PerAppDialModesTests
{
    private static JObject Config(string model)
    {
        var d = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "OpenTabletArtist", "AppTray.cs"))) d = d.Parent;
        var file = Path.Combine(d!.FullName, "external", "OpenTabletDriver", "OpenTabletDriver.Configurations", "Configurations", "Wacom", model + ".json");
        return JObject.Parse(File.ReadAllText(file));
    }

    private static TabletDetailViewModel Make(string model, int aux, int wheels, bool dial)
    {
        var config = Config(model);
        string name = config["Name"]!.ToString();
        var profile = new Profile { Tablet = name, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        var b = profile.BindingSettings;
        b.AuxButtons = new PluginSettingStoreCollection(Enumerable.Repeat((PluginSettingStore)null!, aux));
        b.WheelBindings = Enumerable.Range(0, wheels).Select(_ => new WheelBindingSettings { WheelButtons = new PluginSettingStoreCollection() }).ToList();
        if (dial)
        {
            for (int w = 0; w < wheels; w++)
                DialToggle.ApplyLayout(b, w, DialToggle.KeyFor(w, aux), RingModeBinding.Defaults, RingCentre.Next);
        }
        else
        {
            foreach (var wheel in b.WheelBindings)
            {
                wheel.WheelButtons = new PluginSettingStoreCollection(new PluginSettingStore[] { null! });
                RingModeBinding.ApplyLayout(wheel, RingModeBinding.Defaults, RingCentre.Next);
            }
        }
        var settings = new Settings { Profiles = new ProfileCollection { profile } };
        var device = new FakeDeviceData { TabletsJson = new JArray { new JObject { ["Properties"] = config } } };
        return new TabletDetailViewModel(profile, settings, tabletDigitizer: null, deviceData: device);
    }

    private static void AssertModes(TabletDetailViewModel vm, string where)
    {
        Assert.NotEmpty(vm.Wheels);
        for (int i = 0; i < vm.Wheels.Count; i++)
        {
            Assert.True(vm.Wheels[i].IsOn, $"{where}: wheel {i + 1} should be On");
            Assert.True(vm.Wheels[i].RingModes?.IsOn == true, $"{where}: wheel {i + 1} lost its four-mode editor");
            Assert.False(vm.Wheels[i].ShowPlainWheelPanel, $"{where}: wheel {i + 1} shows the plain Clockwise / Anticlockwise rows");
        }
    }

    [Fact]
    public async System.Threading.Tasks.Task Photoshop_keeps_the_four_mode_Dial_editor_on_both_dials()
    {
        var vm = Make("PTK-870", 10, 2, dial: true);
        Assert.True(vm.WheelsAreDials);
        AssertModes(vm, "All other");
        await vm.AddApplicationAsync(new MacAppCandidate("com.adobe.Photoshop", "Adobe Photoshop", "/Applications/Adobe Photoshop.app"));
        Assert.Equal("com.adobe.Photoshop", vm.SelectedAppBundleId);
        AssertModes(vm, "Adobe Photoshop");
        await vm.AddApplicationAsync(new MacAppCandidate("com.adobe.illustrator", "Adobe Illustrator", "/Applications/Adobe Illustrator.app"));
        AssertModes(vm, "Adobe Illustrator");
        vm.SelectAllAppCommand.Execute(null);
        AssertModes(vm, "All other again");
        vm.SelectAppProfileCommand.Execute("com.adobe.Photoshop");
        AssertModes(vm, "Adobe Photoshop again");
    }

    [Fact]
    public async System.Threading.Tasks.Task A_saved_Photoshop_table_still_shows_the_Dial_modes_when_the_page_opens()
    {
        var vm = Make("PTK-870", 10, 2, dial: true);
        await vm.AddApplicationAsync(new MacAppCandidate("com.adobe.Photoshop", "Adobe Photoshop", "/Applications/Adobe Photoshop.app"));
        var again = Make("PTK-870", 10, 2, dial: true);
        again.SelectAppProfileCommand.Execute("com.adobe.Photoshop");
        Assert.Equal("com.adobe.Photoshop", again.SelectedAppBundleId);
        AssertModes(again, "loaded Adobe Photoshop");
    }

    [Fact]
    public async System.Threading.Tasks.Task Photoshop_keeps_the_four_mode_Touch_Ring_editor()
    {
        var vm = Make("PTK-440", 6, 1, dial: false);
        Assert.False(vm.WheelsAreDials);
        AssertModes(vm, "All other ring");
        await vm.AddApplicationAsync(new MacAppCandidate("com.adobe.Photoshop", "Adobe Photoshop", "/Applications/Adobe Photoshop.app"));
        AssertModes(vm, "Adobe Photoshop ring");
    }
}
