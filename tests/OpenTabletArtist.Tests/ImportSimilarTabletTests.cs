using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 #308 (Digital Groceries 3 Dec 2026: he imported his PTK-440 file while his app showed the PTH-460, Agent K's tablet, and
/// nothing changed for the PTH-460; "y" to offering the file's setup to a tablet with the same buttons and ring).</summary>
[Collection("AppSettings")]
public class ImportSimilarTabletTests : IDisposable
{
    readonly string _tmp = Path.Combine(Path.GetTempPath(), "ota-similar-" + Guid.NewGuid().ToString("N")[..8]);
    readonly Func<string> _a = SettingsBundle.AppDataDir, _o = SettingsBundle.OtdDataDir;

    public ImportSimilarTabletTests()
    {
        SettingsBundle.AppDataDir = () => Path.Combine(_tmp, "app");
        SettingsBundle.OtdDataDir = () => Path.Combine(_tmp, "otd");
        Directory.CreateDirectory(Path.Combine(_tmp, "otd"));
        // This Mac: Agent K's PTH-460, 6 ExpressKeys that do nothing, one ring, its own area and pen curve.
        File.WriteAllText(Path.Combine(_tmp, "otd", "settings.json"), new JObject
        {
            ["Profiles"] = new JArray(Profile("Wacom PTH-460", keys: 6, wheels: 1, set: false, area: "PTH area", curve: "PTH curve")),
        }.ToString());
    }

    public void Dispose()
    {
        SettingsBundle.AppDataDir = _a; SettingsBundle.OtdDataDir = _o;
        try { Directory.Delete(_tmp, true); } catch (IOException) { }
    }

    static JObject Profile(string tablet, int keys, int wheels, bool set, string area, string curve) => new()
    {
        ["Tablet"] = tablet,
        ["OutputMode"] = new JObject { ["Area"] = area },
        ["Filters"] = new JArray(new JObject { ["Curve"] = curve }),
        ["Bindings"] = new JObject
        {
            ["AuxButtons"] = new JArray(Enumerable.Range(1, keys).Select(i => set ? (JToken)new JObject { ["Key"] = $"K{i}" } : JValue.CreateNull())),
            ["WheelBindings"] = new JArray(Enumerable.Range(1, wheels).Select(_ => new JObject { ["Mode"] = set ? "Rotate" : "" })),
        },
    };

    static SettingsBundle.Bundle FileFromAnotherMac(params JObject[] profiles)
    {
        var b = new SettingsBundle.Bundle { Manifest = new JObject { ["format"] = 1 } };
        b.Files["otd-settings.json"] = new JObject { ["Profiles"] = new JArray(profiles) }.ToString();
        b.Files["app-settings.json"] = new JObject
        {
            ["RingModes:Wacom PTK-440:0"] = "the ring modes",
            ["KeyName:Wacom PTK-440:3"] = "Undo",
            ["Theme"] = "dark",
        }.ToString();
        return b;
    }

    [Fact]
    public void A_tablet_with_the_same_buttons_and_ring_is_offered()
    {
        var b = FileFromAnotherMac(Profile("Wacom PTK-440", 6, 1, set: true, "PTK area", "PTK curve"));
        Assert.Equal("Wacom PTK-440", SettingsBundle.SimilarTabletIn(b, "Wacom PTH-460"));
    }

    [Fact]
    public void The_owners_own_file_with_both_tablets_still_offers_the_PTK_440()
    {
        // The export holds the PTH-460 too, not set up: that is the case he hit.
        var b = FileFromAnotherMac(Profile("Wacom PTK-440", 6, 1, set: true, "PTK area", "PTK curve"),
                                Profile("Wacom PTH-460", 6, 1, set: false, "PTH area", "PTH curve"));
        Assert.Equal("Wacom PTK-440", SettingsBundle.SimilarTabletIn(b, "Wacom PTH-460"));
    }

    [Fact]
    public void Different_buttons_or_no_chosen_tablet_offer_nothing()
    {
        Assert.Null(SettingsBundle.SimilarTabletIn(FileFromAnotherMac(Profile("Wacom PTK-640", 8, 1, true, "a", "c")), "Wacom PTH-460"));
        Assert.Null(SettingsBundle.SimilarTabletIn(FileFromAnotherMac(Profile("Wacom PTK-440", 6, 1, true, "a", "c")), null));
        Assert.Null(SettingsBundle.SimilarTabletIn(FileFromAnotherMac(Profile("Wacom PTK-440", 6, 1, true, "a", "c")), "Wacom CTL-4100"));
    }

    [Fact]
    public void Retarget_gives_the_buttons_and_the_apps_own_settings_and_keeps_the_area_and_pen_feel()
    {
        var b = FileFromAnotherMac(Profile("Wacom PTK-440", 6, 1, set: true, "PTK area", "PTK curve"),
                                Profile("Wacom PTH-460", 6, 1, set: false, "PTH area in file", "PTH curve in file"));
        var r = SettingsBundle.Retarget(b, "Wacom PTK-440", "Wacom PTH-460");
        var profiles = (JArray)JObject.Parse(r.Files["otd-settings.json"])["Profiles"]!;
        Assert.Single(profiles.Where(p => (string?)p["Tablet"] == "Wacom PTH-460"));
        var pth = profiles.Single(p => (string?)p["Tablet"] == "Wacom PTH-460");
        var ptk = profiles.Single(p => (string?)p["Tablet"] == "Wacom PTK-440");
        Assert.True(JToken.DeepEquals(ptk["Bindings"], pth["Bindings"]));
        Assert.Equal("PTH area", (string?)pth["OutputMode"]!["Area"]);          // this Mac's own, not the file's or the PTK's
        Assert.Equal("PTH curve", (string?)pth["Filters"]![0]!["Curve"]);
        var app = JObject.Parse(r.Files["app-settings.json"]);
        Assert.Equal("the ring modes", (string?)app["RingModes:Wacom PTH-460:0"]);
        Assert.Equal("Undo", (string?)app["KeyName:Wacom PTH-460:3"]);
        Assert.Equal("the ring modes", (string?)app["RingModes:Wacom PTK-440:0"]);   // the PTK-440's own stay too
        Assert.Equal("dark", (string?)app["Theme"]);
        Assert.Contains("RingModes:Wacom PTK-440:0", b.Files["app-settings.json"]);      // the original file is untouched
        Assert.DoesNotContain("Wacom PTH-460:0", b.Files["app-settings.json"]);
    }

    /// <summary>Build 9 fix (Digital Groceries 3 Dec 2026: "still doesnt work on the Agent Ks model and does the same as before"): only his
    /// PTK-440 is plugged in, so the driver's active tablet is the PTK-440; the question must be about the tablet the app shows.</summary>
    [Fact]
    public async Task The_question_is_about_the_tablet_the_app_shows_not_the_plugged_in_one()
    {
        var b = FileFromAnotherMac(Profile("Wacom PTK-440", 6, 1, set: true, "PTK area", "PTK curve"),
                                   Profile("Wacom PTH-460", 6, 1, set: false, "PTH area in file", "PTH curve in file"));
        var vm = new OpenTabletArtist.ViewModels.BackupViewModel(() => "Wacom PTK-440", null, null)
        {
            ChosenTablet = () => "Wacom PTH-460",
        };
        (string Source, string Target)? asked = null;
        vm.AskUseSimilar = (src, tgt) => { asked = (src, tgt); return Task.FromResult<bool?>(true); };
        vm.Pending = b;
        await vm.OfferSimilarAsync();
        Assert.Equal(("Wacom PTK-440", "Wacom PTH-460"), asked);
        var pth = ((JArray)JObject.Parse(vm.Pending!.Files["otd-settings.json"])["Profiles"]!).Single(p => (string?)p["Tablet"] == "Wacom PTH-460");
        Assert.Equal("K1", (string?)pth["Bindings"]!["AuxButtons"]![0]!["Key"]);
    }

    /// <summary>V35 #349 (Digital Groceries' build 1 test, 16 Dec 2026): closing the question with x or Escape imported the file and his
    /// newer settings were lost. Closing now cancels the whole import: the question returns false and nothing is left to apply.</summary>
    [Fact]
    public async Task Closing_the_question_cancels_the_import()
    {
        var b = FileFromAnotherMac(Profile("Wacom PTK-440", 6, 1, set: true, "PTK area", "PTK curve"),
                                   Profile("Wacom PTH-460", 6, 1, set: false, "PTH area in file", "PTH curve in file"));
        var vm = new OpenTabletArtist.ViewModels.BackupViewModel(() => "Wacom PTK-440", null, null) { ChosenTablet = () => "Wacom PTH-460" };
        vm.AskUseSimilar = (_, _) => Task.FromResult<bool?>(null);
        vm.Pending = b;
        Assert.False(await vm.OfferSimilarAsync());
        Assert.Null(vm.Pending);
        Assert.False(vm.HasPreview);
        Assert.False(vm.PreviewHasChanges);
    }

    /// <summary>V35 #349: "No, import as it is" still imports the file unchanged (the chosen tablet keeps the file's own setup for it).</summary>
    [Fact]
    public async Task No_imports_the_file_as_it_is()
    {
        var b = FileFromAnotherMac(Profile("Wacom PTK-440", 6, 1, set: true, "PTK area", "PTK curve"),
                                   Profile("Wacom PTH-460", 6, 1, set: false, "PTH area in file", "PTH curve in file"));
        var vm = new OpenTabletArtist.ViewModels.BackupViewModel(() => "Wacom PTK-440", null, null) { ChosenTablet = () => "Wacom PTH-460" };
        vm.AskUseSimilar = (_, _) => Task.FromResult<bool?>(false);
        vm.Pending = b;
        Assert.True(await vm.OfferSimilarAsync());
        Assert.Same(b, vm.Pending);
    }
}
