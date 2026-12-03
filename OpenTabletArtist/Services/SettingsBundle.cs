using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OpenTabletArtist.Services;

/// <summary>One line of an import preview: what an imported file would do to this Mac.</summary>
/// <summary>One line of an import preview. <paramref name="Detail"/> is an extra, non-translated qualifier
/// (ring number, app bundle id) or null.</summary>
public sealed record SettingsChange(string Area, string Item, string Kind, string? Detail = null);

/// <summary>What a settings file holds compared with this Mac, shown before anything is applied.</summary>
public sealed record SettingsPreview(string SourceVersion, DateTime Created, IReadOnlyList<SettingsChange> Changes)
{
    public bool HasChanges => Changes.Any(c => c.Kind != "same");
}

/// <summary>
/// Full settings export and import (idea from MockTab by Cyzor, GPL-3; our own code).
/// One file (a zip with the <see cref="Extension"/> extension) holds the app's own preferences
/// (tablets' per-pen and per-app tables, ring modes, language, theme …), OpenTabletDriver's
/// settings (bindings, mapping, filters and calibration), presets and custom tablet configurations.
/// A <em>portable</em> export can be emailed to another user: tablet serial numbers are removed,
/// the home folder is written as "~", and keys that only make sense on this Mac are left out.
/// Every version change makes an automatic local backup; the last <see cref="KeepAutoBackups"/> are kept.
/// </summary>
public static class SettingsBundle
{
    public const string Extension = "tabletsettings";
    /// <summary>The document type declared in Info.plist (UTExportedTypeDeclarations).</summary>
    public const string TypeIdentifier = "com.freetabletapp.mac.tabletsettings";
    public const int FormatVersion = 1;
    public const int KeepAutoBackups = 5;
    public const string LastVersionKey = "backup.lastVersion";
    const string AutoPrefix = "auto-";

    /// <summary>App-settings keys that describe this Mac rather than the user's choices. Never exported
    /// portably and never overwritten by an import.</summary>
    public static readonly string[] MachineKeyPrefixes =
    {
        "daemon.userPath", "backup.", "window.", "Window", "update.", "updater.", "legacyPath",
        "LoginItem", "autostart", "AutoStart", "firstRun", "lastSeen",
    };

    // Test seams: where the data lives. Defaults follow the app and OpenTabletDriver.
    public static Func<string> AppDataDir = () => AppPaths.LocalAppData;
    public static Func<string> OtdDataDir = DefaultOtdDir;
    public static Func<string> HomeDir = () => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static string BackupsDir => Path.Combine(AppDataDir(), "Backups");

    /// <summary>Item 16 (#26): the settings file the connected daemon reported (AppInfo.SettingsFile), set by
    /// the session on each load. The daemon can run with its own data folder (--appdata), so its folder wins
    /// over this process's default; null/empty = not connected yet, use the default.</summary>
    public static volatile string? DaemonSettingsFile;

    /// <summary>The OpenTabletDriver data folder: the connected daemon's, else this process's default.</summary>
    public static string ResolveOtdDir(string? daemonSettingsFile, Func<string> fallback)
    {
        if (!string.IsNullOrWhiteSpace(daemonSettingsFile))
        {
            var dir = Path.GetDirectoryName(daemonSettingsFile);
            if (!string.IsNullOrEmpty(dir)) return dir;
        }
        return fallback();
    }

    static string DefaultOtdDir() => ResolveOtdDir(DaemonSettingsFile, ProcessOtdDir);

    static string ProcessOtdDir()
    {
        try { return OpenTabletDriver.Desktop.AppInfo.Current.AppDataDirectory; }
        catch
        {
            return OperatingSystem.IsMacOS()
                ? Path.Combine(HomeDir(), "Library", "Application Support", "OpenTabletDriver")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenTabletDriver");
        }
    }

    public static string AppVersion =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";

    /// <summary>The suggested file name for an export: tablet model without spaces or punctuation, "_",
    /// then the date as ddMMMyy — e.g. "Intuos4PTK440_30Oct26.tabletsettings"; "TabletApp_30Oct26" when no
    /// tablet is connected. The user can still type another name.</summary>
    public static string SuggestedFileName(string? tabletName, DateTime now)
    {
        var model = new string((tabletName ?? "").Where(char.IsLetterOrDigit).ToArray());
        if (model.StartsWith("Wacom", StringComparison.OrdinalIgnoreCase) && model.Length > 5) model = model[5..];
        // OpenTabletDriver names the Intuos4 by its model code only ("Wacom PTK-440"); add the family name.
        if (Regex.IsMatch(model, "^PTK\\d40", RegexOptions.IgnoreCase)) model = "Intuos4" + model;
        if (model.Length == 0) model = "TabletApp";
        var date = now.ToString("ddMMMyy", System.Globalization.CultureInfo.InvariantCulture);
        return $"{model}_{date}.{Extension}";
    }

    // ---------------------------------------------------------------- export

    /// <summary>Writes every setting into one file at <paramref name="path"/>.</summary>
    public static void Export(string path, bool portable)
    {
        var files = Collect(portable);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        using (var fs = File.Create(tmp))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var manifest = new JObject
            {
                ["format"] = FormatVersion,
                ["app"] = "Tablet App for Mac",
                ["appVersion"] = AppVersion,
                ["created"] = DateTime.UtcNow.ToString("o"),
                ["portable"] = portable,
                ["files"] = new JArray(files.Keys.OrderBy(k => k)),
            };
            Write(zip, "manifest.json", manifest.ToString(Formatting.Indented));
            foreach (var (name, text) in files) Write(zip, name, text);
        }
        File.Move(tmp, path, overwrite: true);
    }

    static void Write(ZipArchive zip, string name, string text)
    {
        var e = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
        w.Write(text);
    }

    /// <summary>The bundle's entries (name → text) as they would be written now.</summary>
    internal static Dictionary<string, string> Collect(bool portable)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        var app = Path.Combine(AppDataDir(), "settings.json");
        if (TryReadJson(app, out var appJson) && appJson is JObject appObj)
        {
            if (portable)
            {
                foreach (var p in appObj.Properties().ToList())
                    if (IsMachineKey(p.Name)) p.Remove();
                RedactPenSerials(appObj);
            }
            files["app-settings.json"] = Finish(appObj, portable);
        }
        var otd = OtdDataDir();
        if (TryReadJson(Path.Combine(otd, "settings.json"), out var otdJson))
            files["otd-settings.json"] = Finish(otdJson!, portable);
        foreach (var (sub, prefix) in new[] { ("Presets", "presets/"), ("Configurations", "configurations/") })
        {
            var d = Path.Combine(otd, sub);
            if (!Directory.Exists(d)) continue;
            foreach (var f in Directory.EnumerateFiles(d, "*.json", SearchOption.AllDirectories))
                if (TryReadJson(f, out var j))
                    files[prefix + Path.GetRelativePath(d, f).Replace('\\', '/')] = Finish(j!, portable);
        }
        return files;
    }

    /// <summary>The same cleaning as an exported portable bundle (serials removed, home folder as ~).</summary>
    internal static string MakePortable(string json) => Finish(JToken.Parse(json), portable: true);

    static string Finish(JToken json, bool portable)
    {
        if (portable)
        {
            RedactSerials(json);
            json = Rewrite(json, s => ToPortablePath(s, HomeDir()));
        }
        return json.ToString(Formatting.Indented);
    }

    public static bool IsMachineKey(string key) =>
        MachineKeyPrefixes.Any(p => key.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    // ---------------------------------------------------------------- redaction (shared with diagnostics)

    static readonly Regex SerialText = new(
        @"(?i)(serial(?:\s*number|_?no|number)?\s*[""']?\s*[:=]\s*[""']?)([^""',\s\]\}\)]+)",
        RegexOptions.Compiled);

    /// <summary>Removes the value of every JSON property whose name mentions a serial number.</summary>
    public static void RedactSerials(JToken token)
    {
        foreach (var p in All(token).OfType<JProperty>().ToList())
            if (p.Name.Contains("serial", StringComparison.OrdinalIgnoreCase) && p.Value.Type is JTokenType.String or JTokenType.Integer)
                p.Value = "[removed]";
    }

    const string PenTablesPrefix = "PerPenTables:", MainPenPrefix = "MainPen:";

    /// <summary>Item 21 (#26): per-pen settings are stored as JSON text inside one preference, keyed by the pen's
    /// serial (Key, Serial), and MainPen holds that serial too. The generic redaction can't see inside the text,
    /// so a portable export blanks them here.</summary>
    internal static void RedactPenSerials(JObject appSettings)
    {
        foreach (var p in appSettings.Properties().ToList())
        {
            if (p.Name.StartsWith(MainPenPrefix, StringComparison.Ordinal)) { p.Value = "[removed]"; continue; }
            if (!p.Name.StartsWith(PenTablesPrefix, StringComparison.Ordinal) || p.Value.Type != JTokenType.String) continue;
            try
            {
                if (JToken.Parse((string)p.Value!) is not JArray pens) continue;
                foreach (var pen in pens.OfType<JObject>())
                {
                    if (pen["Key"] != null) pen["Key"] = "[removed]";
                    if (pen["Serial"] != null)
                    {
                        pen["Serial"] = 0;
                        // Review: a pen with Serial but no Key must still read as redacted on import.
                        if (pen["Key"] == null) pen["Key"] = "[removed]";
                    }
                }
                p.Value = pens.ToString(Formatting.None);
            }
            catch (JsonException) { p.Value = "[removed]"; }   // unreadable: drop rather than leak
        }
    }

    /// <summary>On import, per-pen preferences whose serials were removed can't be matched to a pen here, so
    /// this Mac keeps its own (they'd otherwise overwrite the local pens with unusable entries).</summary>
    internal static bool IsRedactedPenKey(string key, string value) =>
        (key.StartsWith(PenTablesPrefix, StringComparison.Ordinal) || key.StartsWith(MainPenPrefix, StringComparison.Ordinal))
        && value.Contains("[removed]", StringComparison.Ordinal);

    /// <summary>Removes serial numbers from free text such as a log ("Serial: 8HAB001234" → "Serial: [removed]").</summary>
    public static string RedactSerialText(string text) => SerialText.Replace(text, "$1[removed]");

    /// <summary>Writes this user's home folder as "~" so a file works on another Mac.</summary>
    public static string ToPortablePath(string s, string home) =>
        string.IsNullOrEmpty(home) ? s : s.Replace(home.TrimEnd('/') + "/", "~/", StringComparison.Ordinal);

    /// <summary>The reverse of <see cref="ToPortablePath"/> for the importing user.</summary>
    public static string FromPortablePath(string s, string home) =>
        s.StartsWith("~/", StringComparison.Ordinal) ? home.TrimEnd('/') + s.Substring(1) : s;

    static IEnumerable<JToken> All(JToken t) => t is JContainer c ? c.DescendantsAndSelf() : new[] { t };

    static JToken Rewrite(JToken t, Func<string, string> f)
    {
        var copy = t.DeepClone();
        foreach (var v in All(copy).OfType<JValue>().ToList())
            if (v.Type == JTokenType.String && v.Value is string s) v.Value = f(s);
        // App settings store some tables as JSON inside strings; the replace above already covers them.
        return copy;
    }

    static bool TryReadJson(string path, out JToken? json)
    {
        json = null;
        try
        {
            if (!File.Exists(path)) return false;
            json = JToken.Parse(File.ReadAllText(path));
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Settings backup: couldn't read {Path.GetFileName(path)}", ex);
            return false;
        }
    }

    // ---------------------------------------------------------------- import

    public sealed class Bundle
    {
        public JObject Manifest { get; init; } = new();
        public Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>Reads a settings file. Throws <see cref="InvalidDataException"/> when it isn't one.</summary>
    public static Bundle Read(string path)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var zip = ZipFile.OpenRead(path);
            foreach (var e in zip.Entries)
            {
                // Only plain names inside the file; never a path that climbs out of its folder.
                if (e.FullName.EndsWith('/') || e.FullName.Contains("..") || Path.IsPathRooted(e.FullName)) continue;
                if (e.Length > 50_000_000) continue;
                using var r = new StreamReader(e.Open());
                entries[e.FullName] = r.ReadToEnd();
            }
        }
        catch (InvalidDataException) { throw new InvalidDataException("This isn't a Tablet App settings file."); }
        if (!entries.Remove("manifest.json", out var m))
            throw new InvalidDataException("This isn't a Tablet App settings file.");
        var b = new Bundle { Manifest = JObject.Parse(m) };
        if ((int?)b.Manifest["format"] is not int f) throw new InvalidDataException("This isn't a Tablet App settings file.");
        if (f > FormatVersion) throw new InvalidDataException("This settings file was made by a newer version. Update the app first.");
        foreach (var (k, v) in entries) b.Files[k] = v;
        return b;
    }

    /// <summary>What importing <paramref name="b"/> would change, without changing anything.</summary>
    public static SettingsPreview Preview(Bundle b)
    {
        var changes = new List<SettingsChange>();
        var home = HomeDir();
        var current = Collect(portable: false);

        if (b.Files.TryGetValue("app-settings.json", out var appText) && JToken.Parse(appText) is JObject incoming)
        {
            current.TryGetValue("app-settings.json", out var curText);
            var cur = curText == null ? new JObject() : (JObject)JToken.Parse(curText);
            foreach (var p in incoming.Properties())
            {
                if (IsMachineKey(p.Name)) continue;
                if (p.Value.Type == JTokenType.String && IsRedactedPenKey(p.Name, (string)p.Value!)) continue;   // item 21: not imported
                var val = Rewrite(p.Value, s => FromPortablePath(s, home));
                var kind = cur[p.Name] == null ? "new" : JToken.DeepEquals(cur[p.Name], val) ? "same" : "changed";
                var (area, item, detail) = DescribeAppKey(p.Name);
                changes.Add(new SettingsChange(area, item, kind, detail));
            }
            // Item 17 (#26): preferences that exist now but not in the file are removed by the import; show them.
            foreach (var p in cur.Properties())
            {
                if (IsMachineKey(p.Name) || incoming[p.Name] != null) continue;
                var (area, item, detail) = DescribeAppKey(p.Name);
                changes.Add(new SettingsChange(area, item, "removed", detail));
            }
        }
        if (b.Files.TryGetValue("otd-settings.json", out var otdText))
        {
            var inc = JToken.Parse(otdText);
            current.TryGetValue("otd-settings.json", out var curOtd);
            var curTok = curOtd == null ? null : JToken.Parse(curOtd);
            var incProfiles = inc["Profiles"] as JArray ?? new JArray();
            var curProfiles = curTok?["Profiles"] as JArray ?? new JArray();
            foreach (var prof in incProfiles)
            {
                var name = (string?)prof["Tablet"] ?? "?";
                var match = curProfiles.FirstOrDefault(c => (string?)c["Tablet"] == name);
                var kind = match == null ? "new" : JToken.DeepEquals(Normalise(match), Normalise(prof)) ? "same" : "changed";
                changes.Add(new SettingsChange("tablet", name, kind));
            }
            // Item 18 (#26): Apply replaces the whole driver file, so its top-level settings (Tools, the
            // usable-area locks, …) are compared too; otherwise a difference there left Apply disabled.
            if (inc is JObject incObj)
            {
                var curObj = curTok as JObject ?? new JObject();
                foreach (var name in incObj.Properties().Select(p => p.Name).Union(curObj.Properties().Select(p => p.Name)))
                {
                    if (name == "Profiles") continue;
                    var a = incObj[name]; var c = curObj[name];
                    // Review: only in the current driver file. Apply replaces the whole file, so it goes: show it.
                    var kind = a == null ? "removed" : c == null ? "new" : JToken.DeepEquals(a, c) ? "same" : "changed";
                    changes.Add(new SettingsChange("driver", name, kind));
                }
            }
        }
        foreach (var (name, text) in b.Files.Where(f => f.Key.StartsWith("presets/") || f.Key.StartsWith("configurations/")))
        {
            var area = name.StartsWith("presets/") ? "preset" : "config";
            var item = Path.GetFileNameWithoutExtension(name);
            var kind = !current.TryGetValue(name, out var c) ? "new"
                : JToken.DeepEquals(JToken.Parse(c), Rewrite(JToken.Parse(text), s => FromPortablePath(s, home))) ? "same" : "changed";
            changes.Add(new SettingsChange(area, item, kind));
        }
        return new SettingsPreview((string?)b.Manifest["appVersion"] ?? "?", CreatedOf(b.Manifest).ToLocalTime(), changes);
    }

    /// <summary>V33 #283 (2 Dec 2026: a file made on 2 December showed "12 Feb 2026"): when the file was made.
    /// JObject.Parse already turns the ISO text into a date; casting that back to a string gave month-first text,
    /// which day-first Macs (Irish, British) then read with day and month swapped. Use the date as it was read,
    /// and read any plain text without the Mac's own date order.</summary>
    internal static DateTime CreatedOf(JObject manifest)
    {
        var t = manifest["created"];
        if (t is { Type: JTokenType.Date }) return t.Value<DateTime>();
        DateTime.TryParse((string?)t, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind, out var created);
        return created;
    }

    static JToken Normalise(JToken t)
    {
        var c = t.DeepClone();
        RedactSerials(c);
        return c;
    }

    /// <summary>Splits an app-settings key into a distinct preview line: area code, tablet (or setting)
    /// name and an optional qualifier. Keys look like "RingModes:{tablet}:{ring}[:app:{bundle}]",
    /// "PerPenTables:{tablet}", "MainPen:{tablet}", "PerAppTables:{tablet}", "PerAppAllBindings:{tablet}".</summary>
    internal static (string Area, string Item, string? Detail) DescribeAppKey(string key)
    {
        var i = key.IndexOf(':');
        if (i <= 0) return ("pref", key, null);
        var prefix = key.Substring(0, i);
        var rest = key.Substring(i + 1);
        switch (prefix)
        {
            case "RingModes":
            case "RingModesBackup":
            {
                var area = prefix == "RingModes" ? "ring" : "ringbackup";
                string? app = null;
                var a = rest.IndexOf(":app:", StringComparison.Ordinal);
                if (a >= 0) { app = rest.Substring(a + 5); rest = rest.Substring(0, a); }
                string? ring = null;
                var m = Regex.Match(rest, ":(\\d+)$");
                if (m.Success) { rest = rest.Substring(0, m.Index); if (m.Groups[1].Value != "0") ring = "#" + (int.Parse(m.Groups[1].Value) + 1); }
                var detail = string.Join(", ", new[] { ring, app }.Where(x => x != null));
                return (area, rest, detail.Length == 0 ? null : detail);
            }
            case "PerPenTables": return ("pen", rest, null);
            case "MainPen": return ("mainpen", rest, null);
            case "PerAppTables": return ("app", rest, null);
            case "PerAppAllBindings": return ("appbuttons", rest, null);
            default: return ("pref", key, null);
        }
    }

    /// <summary>Test seam: replaces the app preferences with the imported ones (keys where keep() is true stay
    /// as they are); false = the write failed. Defaults to <see cref="AppSettings.ReplaceAll"/> (item 17).</summary>
    internal static Func<IReadOnlyDictionary<string, string>, Func<string, bool>, bool> WritePreferences = AppSettings.ReplaceAll;

    /// <summary>Applies an imported file. Makes an automatic backup first so the import can be undone.
    /// Returns the path of that safety backup.</summary>

    public static string Apply(Bundle b)
    {
        var safety = MakeBackup("before-import");
        var home = HomeDir();
        string Local(string text) => Rewrite(JToken.Parse(text), s => FromPortablePath(s, home)).ToString(Formatting.Indented);

        if (b.Files.TryGetValue("app-settings.json", out var appText) && JToken.Parse(Local(appText)) is JObject inc)
        {
            var values = new Dictionary<string, string>();
            var keptPens = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in inc.Properties())
            {
                if (IsMachineKey(p.Name)) continue;
                var v = p.Value.Type == JTokenType.String ? (string)p.Value! : p.Value.ToString(Formatting.None);
                if (IsRedactedPenKey(p.Name, v)) { keptPens.Add(p.Name); continue; }   // item 21: keep this Mac's own pens
                values[p.Name] = v;
            }
            // Item 17 (#26): replace, don't merge: preferences added after the backup are removed too,
            // except machine keys and the redacted pen entries skipped above (review of #49 + #53).
            // Item 20 (#26): a failed write must not be reported as restored. Stop before the driver files.
            if (!WritePreferences(values, k => IsMachineKey(k) || keptPens.Contains(k)))
                throw new IOException("Couldn't save the imported app settings.");
        }
        var otd = OtdDataDir();
        Directory.CreateDirectory(otd);
        if (b.Files.TryGetValue("otd-settings.json", out var otdText))
        {
            var incoming = JToken.Parse(Local(otdText));
            // A portable file has serials removed; keep this Mac's own where the tablet matches.
            var curPath = Path.Combine(otd, "settings.json");
            if (TryReadJson(curPath, out var cur) && cur != null) KeepLocalSerials(incoming, cur);
            WriteAtomic(curPath, incoming.ToString(Formatting.Indented));
        }
        foreach (var (name, text) in b.Files)
        {
            // Item 22 (#26): a crafted file must not write outside Presets/ or Configurations/.
            var full = name.StartsWith("presets/") ? SafeDestination(Path.Combine(otd, "Presets"), name["presets/".Length..])
                : name.StartsWith("configurations/") ? SafeDestination(Path.Combine(otd, "Configurations"), name["configurations/".Length..])
                : null;
            if (full == null) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            WriteAtomic(full, Local(text));
        }
        return safety;
    }

    // ── V33 #308 (Digital Groceries 3 Dec 2026: he imported his PTK-440 file while his app showed the PTH-460, Agent K's tablet, and nothing
    //    changed for the PTH-460; "y" to: when the chosen tablet has the same buttons and ring as a tablet in the file, offer to use them). ──

    /// <summary>V33 #308: the tablet in <paramref name="b"/> whose ExpressKeys and wheels match <paramref name="target"/>'s on this Mac
    /// (same number of each), when it is another model and its button setup differs from what the file has for
    /// <paramref name="target"/>; null when there is none, or this Mac has no settings for <paramref name="target"/>.</summary>
    public static string? SimilarTabletIn(Bundle b, string? target)
    {
        if (string.IsNullOrWhiteSpace(target) || !b.Files.TryGetValue("otd-settings.json", out var text)) return null;
        if (LocalProfile(target) is not { } local) return null;
        var want = Layout(local);
        if (want.Keys + want.Wheels == 0) return null;
        JArray? incoming;
        try { incoming = JToken.Parse(text)["Profiles"] as JArray; } catch (JsonException) { return null; }
        if (incoming == null) return null;
        var sameInFile = incoming.OfType<JObject>().FirstOrDefault(p => (string?)p["Tablet"] == target);
        foreach (var prof in incoming.OfType<JObject>())
        {
            var name = (string?)prof["Tablet"];
            if (string.IsNullOrEmpty(name) || name == target || Layout(prof) != want) continue;
            if (sameInFile != null && JToken.DeepEquals(sameInFile[BindingsKey], prof[BindingsKey])) continue;
            return name;
        }
        return null;
    }

    /// <summary>The ExpressKeys and wheels a profile has (its AuxButtons and WheelBindings lists).</summary>
    internal static (int Keys, int Wheels) Layout(JToken profile) =>
        ((profile[BindingsKey]?["AuxButtons"] as JArray)?.Count ?? 0, (profile[BindingsKey]?["WheelBindings"] as JArray)?.Count ?? 0);

    /// <summary>Build 10 fix (Digital Groceries' diagnostics 3 Dec 2026 21:55: "Import: no tablet in the file with the same buttons and ring as
    /// Wacom PTH-460"): the driver's settings.json names a profile's bindings "Bindings" (OpenTabletDriver's Profile.BindingSettings has
    /// [JsonProperty("Bindings")]); builds 9 and 10 looked for "BindingSettings", found no keys on either tablet, so never offered.</summary>
    internal const string BindingsKey = "Bindings";

    /// <summary>This Mac's driver profile for <paramref name="tablet"/>, or null.</summary>
    internal static JObject? LocalProfile(string tablet) =>
        TryReadJson(Path.Combine(OtdDataDir(), "settings.json"), out var cur) && cur?["Profiles"] is JArray list
            ? list.OfType<JObject>().FirstOrDefault(p => (string?)p["Tablet"] == tablet)
            : null;

    /// <summary>V33 #308: <paramref name="b"/> with <paramref name="source"/>'s button setup given to <paramref name="target"/> as well:
    /// the driver profile of <paramref name="target"/> is this Mac's own, with the file's BindingSettings of <paramref name="source"/>
    /// (pen buttons, ExpressKeys, Touch Ring; the profile's "Bindings"); its area, pressure curve and other filters stay this tablet's own, because they depend on
    /// the model. The app's own per-tablet settings (Touch Ring modes, key labels, per-application and per-pen tables, the radial menu)
    /// are copied from <paramref name="source"/>'s names to <paramref name="target"/>'s. Everything else in the file is unchanged.</summary>
    public static Bundle Retarget(Bundle b, string source, string target)
    {
        var copy = new Bundle { Manifest = (JObject)b.Manifest.DeepClone() };
        foreach (var (k, v) in b.Files) copy.Files[k] = v;
        if (copy.Files.TryGetValue("otd-settings.json", out var otdText) && JToken.Parse(otdText) is JObject otd
            && otd["Profiles"] is JArray profiles
            && profiles.OfType<JObject>().FirstOrDefault(p => (string?)p["Tablet"] == source) is { } from)
        {
            var mine = LocalProfile(target)?.DeepClone() as JObject ?? (JObject)from.DeepClone();
            mine["Tablet"] = target;
            mine[BindingsKey] = from[BindingsKey]?.DeepClone();
            foreach (var old in profiles.OfType<JObject>().Where(p => (string?)p["Tablet"] == target).ToList()) old.Remove();
            profiles.Add(mine);
            copy.Files["otd-settings.json"] = otd.ToString(Formatting.Indented);
        }
        if (copy.Files.TryGetValue("app-settings.json", out var appText) && JToken.Parse(appText) is JObject app)
        {
            foreach (var prop in app.Properties().ToList())
            {
                var parts = prop.Name.Split(':');
                if (!parts.Contains(source)) continue;
                var key = string.Join(":", parts.Select(x => x == source ? target : x));
                app[key] = prop.Value.DeepClone();
            }
            copy.Files["app-settings.json"] = app.ToString(Formatting.Indented);
        }
        return copy;
    }

    /// <summary>A portable file has serials replaced by "[removed]"; put this Mac's own back. Item 19 (#26): inside
    /// a profile the serial comes from the local profile for the SAME tablet (matched by name), never from the
    /// profile at the same position, so a reordered file can't swap serials; no matching tablet = no serial.</summary>
    internal static void KeepLocalSerials(JToken incoming, JToken current)
    {
        var curProfiles = current["Profiles"] as JArray;
        foreach (var p in All(incoming).OfType<JProperty>().ToList())
        {
            if (!p.Name.Contains("serial", StringComparison.OrdinalIgnoreCase) || (string?)p.Value != "[removed]") continue;
            var profile = p.Ancestors().OfType<JObject>().FirstOrDefault(o => o.Parent is JArray a && a.Parent is JProperty { Name: "Profiles" } pr && pr.Parent == incoming);
            JToken? local;
            if (profile != null)
            {
                var tablet = (string?)profile["Tablet"];
                var match = curProfiles?.OfType<JObject>().FirstOrDefault(c => tablet != null && (string?)c["Tablet"] == tablet);
                var rel = p.Path.Substring(profile.Path.Length).TrimStart('.');
                local = match?.SelectToken(rel);
            }
            else local = current.SelectToken(p.Path);
            p.Value = local?.DeepClone() ?? JValue.CreateNull();
        }
    }

    /// <summary>Item 22 (#26): where an imported file may be written, or null when it would land anywhere but
    /// inside <paramref name="folder"/>: absolute names, ".." steps, backslashes, empty names, non-.json files,
    /// a sibling folder whose name merely starts the same ("Presets-evil"), or a path through a symbolic link.</summary>
    internal static string? SafeDestination(string folder, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || relative.Contains('\\') || relative.Contains('\0')
            || Path.IsPathRooted(relative) || relative.StartsWith('~')
            || !relative.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            return null;
        var parts = relative.Split('/');
        if (parts.Any(p => p.Length == 0 || p == "." || p == "..")) return null;
        var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, relative));
        if (!full.StartsWith(root, StringComparison.Ordinal)) return null;
        // No symbolic links on the way (they could point anywhere).
        for (var d = new DirectoryInfo(Path.GetDirectoryName(full)!); d != null && d.FullName.Length > root.Length - 1; d = d.Parent)
            if (d.Exists && d.LinkTarget != null) return null;
        if (File.Exists(full) && new FileInfo(full).LinkTarget != null) return null;
        return full;
    }

    static void WriteAtomic(string path, string text)
    {
        var tmp = path + ".import-tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }

    // ---------------------------------------------------------------- automatic backups

    /// <summary>Writes a full local backup into <see cref="BackupsDir"/> and prunes old automatic ones.</summary>
    public static string MakeBackup(string reason)
    {
        Directory.CreateDirectory(BackupsDir);
        var safeReason = Regex.Replace(reason, "[^A-Za-z0-9._-]", "_");
        var path = Path.Combine(BackupsDir, $"{AutoPrefix}{DateTime.Now:yyyy-MM-dd-HHmmss}-{safeReason}.{Extension}");
        Export(path, portable: false);
        Prune();
        return path;
    }

    /// <summary>Keeps the newest <see cref="KeepAutoBackups"/> automatic backups.</summary>
    public static void Prune()
    {
        if (!Directory.Exists(BackupsDir)) return;
        foreach (var old in Directory.EnumerateFiles(BackupsDir, AutoPrefix + "*." + Extension)
                     .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).Skip(KeepAutoBackups))
        {
            try { File.Delete(old); } catch (Exception ex) { AppLog.Debug("Couldn't prune an old backup.", ex); }
        }
    }

    public static IReadOnlyList<string> AutoBackups() =>
        Directory.Exists(BackupsDir)
            ? Directory.EnumerateFiles(BackupsDir, AutoPrefix + "*." + Extension)
                .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).ToList()
            : Array.Empty<string>();

    /// <summary>On the first launch of a new version, back everything up. Never throws.</summary>
    public static string? AutoBackupIfVersionChanged(string? version = null)
    {
        try
        {
            version ??= AppVersion;
            var last = AppSettings.Get(LastVersionKey);
            if (last == version) return null;
            string? path = null;
            var hasAnything = File.Exists(Path.Combine(AppDataDir(), "settings.json"))
                              || File.Exists(Path.Combine(OtdDataDir(), "settings.json"));
            if (hasAnything)
                path = MakeBackup($"v{Regex.Replace(last ?? "old", "[^A-Za-z0-9.-]", "_")}-to-v{Regex.Replace(version, "[^A-Za-z0-9.-]", "_")}");
            AppSettings.Set(LastVersionKey, version);
            if (path != null) AppLog.Info($"Settings backup made before first run of version {version}: {path}");
            return path;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Automatic settings backup failed.", ex);
            return null;
        }
    }
}
