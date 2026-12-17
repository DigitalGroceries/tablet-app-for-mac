using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace OpenTabletArtist.Services;

/// <summary>
/// V33 #286 (Digital Groceries, 2 Dec 2026, with the Logic Pro keys on screen: "next to each ExpressKey can be added a custom
/// label reminding the user what this button do"): the user's own name for each ExpressKey, such as "Play / Stop".
/// Kept like the per-key On/Off (<see cref="AuxKeyOffStore"/>): one app-settings entry per table, so every application,
/// and every extra pen, has its own names. <c>KeyNames:{tablet}</c> (All), <c>KeyNames:{tablet}:app:{bundleId}</c>,
/// <c>KeyNames:{tablet}:pen:{penKey}</c>. The value is a JSON object <c>{ "1": "Play / Stop" }</c> by button number
/// (1-based, the driver's own number). A key that is not listed has no name. Settings files carry these entries.
/// </summary>
public static class KeyNameStore
{
    /// <summary>The longest name kept; longer ones are cut, so a row stays one or two lines.</summary>
    public const int MaxLength = 40;

    /// <summary>The names' entry for the table whose On/Off entry is <paramref name="auxKeyOffScope"/>.</summary>
    public static string ScopeOf(string auxKeyOffScope) =>
        auxKeyOffScope.StartsWith("AuxKeyOff", StringComparison.Ordinal)
            ? "KeyNames" + auxKeyOffScope["AuxKeyOff".Length..]
            : "KeyNames:" + auxKeyOffScope;

    public static Dictionary<int, string> Load(string scopeKey)
    {
        var raw = AppSettings.Get(scopeKey);
        if (string.IsNullOrWhiteSpace(raw)) return new();
        try
        {
            return JsonConvert.DeserializeObject<Dictionary<int, string>>(raw) ?? new();
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Couldn't read the key names ({scopeKey}).", ex);
            return new();
        }
    }

    /// <summary>The name as it is kept: trimmed, one line, at most <see cref="MaxLength"/> characters; null when empty.</summary>
    public static string? Clean(string? name)
    {
        if (name == null) return null;
        var one = string.Join(' ', name.Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (one.Length == 0) return null;
        return one.Length > MaxLength ? one[..MaxLength].TrimEnd() : one;
    }

    /// <summary>Give key <paramref name="button"/> a name, or remove it (null or blank). Returns the name kept.</summary>
    public static string? Set(string scopeKey, int button, string? name)
    {
        var names = Load(scopeKey);
        var clean = Clean(name);
        if (clean == null) names.Remove(button); else names[button] = clean;
        if (names.Count == 0) { if (!string.IsNullOrEmpty(AppSettings.Get(scopeKey))) AppSettings.Remove(scopeKey); }
        else AppSettings.Set(scopeKey, JsonConvert.SerializeObject(names));
        return clean;
    }

    /// <summary>V33 #303: the Touch Ring centre button's name is kept with the ExpressKeys' names under this number (above any key).</summary>
    public static int RingCentreKey(int wheelIndex) => 100 + wheelIndex;

    /// <summary>V35 #358: a pen button's press (0 its own press, 1 long, 2 double) keeps the name of the application action picked for
    /// it, as an ExpressKey does, under this number (above the ring centres).</summary>
    public static int PenPressKey(int penButton, int press) => 200 + penButton * 10 + press;

    /// <summary>A new application starts with All's keys, so it starts with All's names too.</summary>
    public static void CopyScope(string fromScopeKey, string toScopeKey)
    {
        var raw = AppSettings.Get(fromScopeKey);
        if (string.IsNullOrWhiteSpace(raw)) return;
        AppSettings.Set(toScopeKey, raw);
    }
}
