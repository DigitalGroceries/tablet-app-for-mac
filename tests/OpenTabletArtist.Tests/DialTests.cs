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
