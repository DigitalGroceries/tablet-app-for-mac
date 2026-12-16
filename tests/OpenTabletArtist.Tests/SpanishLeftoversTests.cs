using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>TASKS #20: es.json has a Spanish value for every English key. A value may equal the English one only
/// for names that stay the same in Spanish (brands, macOS setting names the file keeps in English, technical
/// abbreviations, and words spelt the same).</summary>
public class SpanishLeftoversTests
{
    /// <summary>Keys whose Spanish value is meant to equal the English one, and why.</summary>
    public static readonly IReadOnlyDictionary<string, string> SameAsEnglish = new Dictionary<string, string>
    {
        ["app.name"] = "product name",
        ["binding.app.tab"] = "V35 #343: 'app' is the word es.json already uses (radial.choose_app \"Elegir app…\")",
        ["keymap.fn.command"] = "the name printed on the Mac's Command key",
        ["keymap.fn.option"] = "the name printed on the Mac's Option key",
        ["keymap.fn.shift"] = "the name printed on the Shift key",
        ["nav.scribble"] = "the app's Scribble page name",
        ["settings.tab.dev"] = "technical abbreviation",
        ["perm.input_monitoring"] = "macOS setting name, kept in English throughout es.json",
        ["perm.accessibility"] = "macOS setting name, kept in English throughout es.json",
        ["perm.device_control"] = "macOS setting name, kept in English throughout es.json",
        ["advanced.tab.plugins"] = "'plugins' is the usual Spanish word too",
        ["tablet.tab.expresskeys"] = "Wacom feature name",
        ["tablet.dial.enable_all"] = "V33 #267: Wacom part name (plural), kept in English like tablet.tab.dial",
        ["tablet.dial.n"] = "V33 #267: Wacom part name with its number, kept in English like tablet.tab.dial",
        ["tablet.key.n"] = "V33 #267: Wacom key name with its number (ExpressKey), kept in English like tablet.tab.expresskeys",
        ["binding.dial.toggle"] = "V33 #267: Wacom function name (Dial toggle), kept in English until a second reader checks (team rule 7.8)",
        ["binding.dial.text"] = "V33 #267: new sentence, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.key.name_hint"] = "V33 #286: new key-name text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.expresskeys.frame_hint"] = "V33: new hint, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.key.find"] = "V33 #293: his own words for the menu item (3 Dec 2026), kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.key.find_hint"] = "V33 #293: new hint, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.key.find_none"] = "V33 #293: new hint, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.app.menu_remove"] = "V33 #297: new right-click item, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.app.menu_add"] = "V33 #298: new right-click item, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["manual.install_elsewhere"] = "V33: new manual line, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.ring.actions_button"] = "V33 #303: new button, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.ring.no_pairs"] = "V33 #303: new menu line, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.ring.single_only"] = "V33 #303: new search line, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["backup.import.not_settings"] = "V33 #307: new import line, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.key.actions"] = "V33 #287: new menu heading, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["backup.import.same"] = "V33 #285: new import text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["backup.import.done_restart"] = "V33 #285: new import text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["backup.import.done_reopen"] = "V33 #285: new import text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["backup.import.notice"] = "V33 #285: new import text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.expresskeys.label_hint"] = "V33: new About line, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.key.menu_tip"] = "V33: new key-menu tip, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.key.name_keys"] = "V33 #286: new key-name text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.app.browse_several"] = "V33 #282: new sentence, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["binding.strip.toggle"] = "V33 #273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["binding.strip.toggle_left"] = "V33 #273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["binding.strip.toggle_right"] = "V33 #273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["binding.strip.text"] = "V33 #273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.strip.toggle_key"] = "V33 #273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.strip.no_key"] = "V33 #273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.strip.mode1_only"] = "V33 #273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.strip.no_mode"] = "V33 #273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.strip.note.keys"] = "V33 #273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.strip.note.keys_one"] = "V33 #273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.strip.about"] = "V33 #267/#273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.strip.about_many"] = "V33 #267/#273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.about"] = "V33 #267/#273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.about_many"] = "V33 #267/#273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.strip.about_turns"] = "V33 #267/#273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.about_turns"] = "V33 #267/#273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.strip.about_check"] = "V33 #267/#273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.about_check"] = "V33 #267/#273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.about_enable_all"] = "V33 #267/#273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.about_enable"] = "V33 #267/#273: new text, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.note.keys"] = "V33 #267: new sentence, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.note.keys_one"] = "V33 #267: new sentence, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.mode1_only"] = "V33 #267: new sentence, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.no_mode"] = "V33 #267: new sentence, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.one_mode"] = "V33 #267: new sentence, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.dial.n_modes"] = "V33 #267: new sentence, kept in English until a second reader checks a Spanish one (team rule 7.8)",
        ["tablet.tab.dial"] = "V33 #273: Wacom part name, kept in English until a second reader checks a Spanish word (team rule 7.8)",
        ["tablet.tab.json"] = "file format",
        ["tablet.mapping.diagonal"] = "same word in Spanish",
        ["radial.no"] = "No is the same word in Spanish",
        ["scribble.azal"] = "azimuth / altitude abbreviation",
    };

    static string I18nDir()
    {
        var d = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !Directory.Exists(Path.Combine(d.FullName, "OpenTabletArtist", "Assets", "i18n"))) d = d.Parent;
        Assert.NotNull(d);
        return Path.Combine(d!.FullName, "OpenTabletArtist", "Assets", "i18n");
    }

    static Dictionary<string, string> Load(string code) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(I18nDir(), code + ".json")))!;

    [Fact]
    public void Spanish_HasEveryKey_AndNoEnglishLeftovers()
    {
        var en = Load("en");
        var es = Load("es");
        var missing = en.Keys.Where(k => !es.ContainsKey(k)).ToList();
        Assert.True(missing.Count == 0, "es.json lacks: " + string.Join(", ", missing));
        var leftovers = en.Where(p => es.TryGetValue(p.Key, out var v) && v == p.Value && !SameAsEnglish.ContainsKey(p.Key))
            .Select(p => $"{p.Key} = \"{p.Value}\"").ToList();
        Assert.True(leftovers.Count == 0, "es.json still English: " + string.Join("; ", leftovers));
    }

    [Fact]
    public void Spanish_SaysTableta_NotTablet()
    {
        // Product names keep their English word.
        string[] names = { "Tablet App for Mac", "Wacom Tablet Utility", "Tablet Software" };
        foreach (var (k, v) in Load("es"))
        {
            var text = names.Aggregate(v, (t, n) => t.Replace(n, ""));
            Assert.False(System.Text.RegularExpressions.Regex.IsMatch(text, @"\b[Tt]ablets?\b"), $"{k}: {v}");
        }
    }

    [Fact]
    public void Spanish_KeepsThePlaceholders()
    {
        var en = Load("en");
        var rx = new System.Text.RegularExpressions.Regex(@"\{\w+\}");
        foreach (var (k, v) in Load("es"))
        {
            if (!en.TryGetValue(k, out var e)) continue;
            Assert.Equal(rx.Matches(e).Select(m => m.Value).OrderBy(x => x), rx.Matches(v).Select(m => m.Value).OrderBy(x => x));
        }
    }
}
