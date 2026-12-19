using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V35 #344: the Dial, Touch Strip, import and key-menu lines that were left in English in every
/// language. Each language keeps its own text, and the {placeholders} stay.</summary>
public class TranslationHeldEnglishTests
{
    private static readonly string[] Keys =
    {
        "tablet.tab.dial",
        "tablet.app.browse_several",
        "binding.strip.toggle", "binding.strip.toggle_left", "binding.strip.toggle_right", "binding.strip.text",
        "tablet.strip.toggle_key", "tablet.strip.no_key", "tablet.strip.mode1_only", "tablet.strip.no_mode",
        "tablet.strip.note.keys", "tablet.strip.note.keys_one", "tablet.strip.about", "tablet.strip.about_many",
        "tablet.dial.about", "tablet.dial.about_many", "tablet.strip.about_turns", "tablet.dial.about_turns",
        "tablet.strip.about_check", "tablet.dial.about_check", "tablet.dial.about_enable_all", "tablet.dial.about_enable",
        "tablet.dial.note.keys", "tablet.dial.note.keys_one", "tablet.dial.mode1_only", "tablet.dial.no_mode",
        "tablet.dial.one_mode", "tablet.dial.n_modes", "binding.dial.toggle", "binding.dial.text",
        "tablet.key.name_hint", "tablet.key.name_keys", "tablet.key.menu_tip", "tablet.expresskeys.frame_hint",
        "tablet.key.actions", "backup.import.same", "backup.import.done_restart", "backup.import.done_reopen",
        "backup.import.notice", "tablet.expresskeys.label_hint", "tablet.key.find", "tablet.key.find_hint",
        "tablet.key.find_none", "tablet.app.menu_remove", "tablet.app.menu_add", "manual.install_elsewhere",
        "tablet.ring.actions_button", "tablet.ring.no_pairs", "tablet.ring.single_only", "backup.import.not_settings",
        // 18 Dec 2026: the 8 that were English in 11 languages (only Spanish had them)
        "radial.use_all", "tablet.ring.centre_menu", "tablet.ring.centre_name_keys", "home.not_found_hint_click",
        "backup.import.similar_title", "backup.import.similar_text", "backup.import.similar_no", "backup.import.similar_yes",
        // 19 Dec 2026, Grok Bot's check: the switch for several dials was English, so the help quoted a name nobody saw
        "tablet.dial.enable_all",
    };

    private static string I18n()
    {
        var d = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !Directory.Exists(Path.Combine(d.FullName, "OpenTabletArtist", "Assets", "i18n"))) d = d.Parent;
        Assert.NotNull(d);
        return Path.Combine(d!.FullName, "OpenTabletArtist", "Assets", "i18n");
    }

    [Fact]
    public void Every_language_has_its_own_text()
    {
        Assert.Equal(59, Keys.Length);
        var en = JObject.Parse(File.ReadAllText(Path.Combine(I18n(), "en.json")));
        var files = Directory.GetFiles(I18n(), "*.json").Where(f => Path.GetFileName(f) != "en.json").ToList();
        Assert.True(files.Count >= 12);
        var rx = new Regex(@"\{\w+\}");
        foreach (var key in Keys)
        {
            var english = (string?)en[key];
            Assert.False(string.IsNullOrWhiteSpace(english), key);
            foreach (var file in files)
            {
                var value = (string?)JObject.Parse(File.ReadAllText(file))[key];
                Assert.False(string.IsNullOrWhiteSpace(value), $"{Path.GetFileName(file)} has no {key}");
                Assert.True(value != english, $"{Path.GetFileName(file)}: {key} is still English");
                Assert.Equal(
                    rx.Matches(english!).Select(m => m.Value).OrderBy(x => x),
                    rx.Matches(value!).Select(m => m.Value).OrderBy(x => x));
            }
        }
    }
}
