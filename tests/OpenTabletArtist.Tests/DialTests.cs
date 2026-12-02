using System.IO;
using Newtonsoft.Json.Linq;
using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 #267 (Digital Groceries, 2 Dec 2026: "the newest big Wacom Intuos Pro models have two rockers"; agreed: a
/// Dial 1 / Dial 2 switch): the 2025 Intuos Pro's two dials are told apart from Touch Rings and Touch Strips, from the driver's
/// own file for that tablet.</summary>
public class DialTests
{
    private static TabletAboutInfo FromDriverFile(string model)
    {
        var d = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "OpenTabletArtist", "AppTray.cs"))) d = d.Parent;
        Assert.NotNull(d);
        var file = Path.Combine(d!.FullName, "external", "OpenTabletDriver", "OpenTabletDriver.Configurations", "Configurations", "Wacom", model + ".json");
        var config = JObject.Parse(File.ReadAllText(file));
        return TabletAboutInfo.From(new JArray { new JObject { ["Properties"] = config } }, config["Name"]!.ToString())!;
    }

    [Theory]
    [InlineData("PTK-670")]
    [InlineData("PTK-870")]
    public void The_2025_Intuos_Pro_has_two_dials_of_24_clicks(string model)
    {
        var info = FromDriverFile(model);
        Assert.True(info.WheelsAreDials);
        Assert.Equal(24, info.DialClicksPerTurn);
        Assert.Equal(2, info.WheelCount);
        Assert.False(info.WheelsAreTouchStrips);
    }

    [Theory]
    [InlineData("PTK-440")]    // Intuos4 Small: a Touch Ring
    [InlineData("DTZ-2100")]   // Cintiq 21UX: two Touch Strips
    public void Rings_and_strips_are_not_dials(string model)
    {
        var info = FromDriverFile(model);
        Assert.False(info.WheelsAreDials);
        Assert.Null(info.DialClicksPerTurn);
    }
}

/// <summary>V33 #267: a dial's step is whole clicks (15 deg each on the 2025 Intuos Pro), never finer than one click.</summary>
public class DialStepTests
{
    [Theory]
    [InlineData(5, 15)]     // finer than a click: one click
    [InlineData(10, 15)]
    [InlineData(15, 15)]
    [InlineData(20, 15)]
    [InlineData(25, 30)]    // nearest whole number of clicks
    [InlineData(45, 45)]
    public void A_dial_step_is_whole_clicks(double asked, double written) =>
        Assert.Equal(written, DialStep.Snap(asked, 24), 3);

    [Fact]
    public void Rings_and_strips_keep_their_step() => Assert.Equal(5, DialStep.Snap(5, null), 3);
}

/// <summary>V33 #273 (Digital Groceries, 2 Dec 2026): the tab is named after the part the tablet has - "Touch Ring", "Dial" or
/// "Touch Strip".</summary>
public class WheelsTabLabelTests
{
    private static JObject Config(string model)
    {
        var d = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "OpenTabletArtist", "AppTray.cs"))) d = d.Parent;
        var file = Path.Combine(d!.FullName, "external", "OpenTabletDriver", "OpenTabletDriver.Configurations", "Configurations", "Wacom", model + ".json");
        return JObject.Parse(File.ReadAllText(file));
    }

    private static string LabelFor(string model, bool strips)
    {
        var config = Config(model);
        string name = config["Name"]!.ToString();
        var profile = new OpenTabletDriver.Desktop.Profiles.Profile { Tablet = name, OutputMode = new OpenTabletDriver.Desktop.Reflection.PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new OpenTabletDriver.Desktop.Profiles.ProfileCollection { profile } };
        var device = new FakeDeviceData { TabletsJson = new JArray { new JObject { ["Properties"] = config } } };
        var vm = new OpenTabletArtist.ViewModels.TabletDetailViewModel(profile, settings, tabletDigitizer: null, deviceData: device);
        OpenTabletArtist.ViewModels.ButtonBinding Row(string l) => new(0, AuxBinding.Unbound, isOtherBinding: false, otherLabel: "", canEdit: true, applyBinding: null, label: l);
        vm.Wheels = new System.Collections.Generic.List<OpenTabletArtist.ViewModels.WheelEditor>
        {
            new(0, "1", false, Row("Clockwise"), Row("Anticlockwise"), new System.Collections.Generic.List<OpenTabletArtist.ViewModels.ButtonBinding>(), 15, 15, 15, null, isStrip: strips),
        };
        return vm.WheelsTabLabel;
    }

    [Fact] public void A_ring_tablet_shows_Touch_Ring() => Assert.Equal("Touch Ring", LabelFor("PTK-440", strips: false));
    [Fact] public void The_2025_Intuos_Pro_shows_Dial() => Assert.Equal("Dial", LabelFor("PTK-670", strips: false));
    [Fact] public void A_strip_tablet_shows_Touch_Strip() => Assert.Equal("Touch Strip", LabelFor("DTZ-2100", strips: true));
}
