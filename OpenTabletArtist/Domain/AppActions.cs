using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.Domain;

/// <summary>One action an application offers, with its default shortcut: "Play / Stop" = Space.</summary>
public sealed record AppAction(string Group, string Name, AuxCombo Combo, string Official);

/// <summary>One application's action list (Assets/actions/*.json).</summary>
public sealed record AppActionList(string App, IReadOnlyList<string> BundleIds, IReadOnlyList<string> Sources,
    IReadOnlyList<(string Group, IReadOnlyList<AppAction> Actions)> Groups)
{
    public IEnumerable<AppAction> All => Groups.SelectMany(g => g.Actions);
}

/// <summary>
/// V33 #287 (Digital Groceries 2 Dec 2026: "It is actually best if our app knows most key combinations and the user can choose a label
/// according to the app he is setting up instead of searching what keyboard combination executes the action in that specific app"):
/// the built-in action lists. Each list is taken only from the maker's own shortcut list (named in its "sources") and holds the
/// application's DEFAULT shortcuts; a user who changed a shortcut inside the application still sets that key by hand.
/// Keys are written "Shift+Cmd+Z": modifiers Ctrl, Shift, Alt (Option), Cmd, then one key by the driver's own name.
/// </summary>
public static class AppActions
{
    private static readonly Lazy<IReadOnlyList<AppActionList>> Lists = new(LoadAll);

    /// <summary>Every list in the app.</summary>
    public static IReadOnlyList<AppActionList> All => Lists.Value;

    /// <summary>The list for an application, by its bundle id (case ignored), or null. An exact id wins; a list id ending in "*"
    /// matches every id that starts with the part before it, for makers who put the year in the id ("com.corel.Painter2023").</summary>
    public static AppActionList? For(string? bundleId) =>
        string.IsNullOrEmpty(bundleId) ? null
            : All.FirstOrDefault(l => l.BundleIds.Any(b => string.Equals(b, bundleId, StringComparison.OrdinalIgnoreCase)))
              ?? All.FirstOrDefault(l => l.BundleIds.Any(b => Matches(b, bundleId)));

    /// <summary>True when a list's id ending in "*" covers this bundle id: "com.corel.Painter*" = starts with, and "*artrage*" =
    /// contains, for a maker whose Mac id isn't published anywhere we could check (the app's name is always in it).</summary>
    internal static bool Matches(string listId, string bundleId)
    {
        if (!listId.EndsWith('*')) return false;
        if (listId.StartsWith('*'))
            return listId.Length > 4 && bundleId.Contains(listId[1..^1], StringComparison.OrdinalIgnoreCase);
        return listId.Length > 1 && bundleId.StartsWith(listId[..^1], StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"Shift+Cmd+Z" → the combo, or null when a part is not known.</summary>
    public static AuxCombo? ParseKeys(string? keys)
    {
        if (string.IsNullOrWhiteSpace(keys)) return null;
        bool ctrl = false, shift = false, alt = false, cmd = false;
        var parts = keys.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return null;
        foreach (var m in parts[..^1])
            switch (m.ToLowerInvariant())
            {
                case "ctrl": case "control": ctrl = true; break;
                case "shift": shift = true; break;
                case "alt": case "opt": case "option": alt = true; break;
                case "cmd": case "command": cmd = true; break;
                default: return null;
            }
        var key = parts[^1];
        if (!AuxKeyBinding.IsKnownKey(key)) return null;
        return new AuxCombo(ctrl, shift, alt, key, cmd);
    }

    internal static AppActionList Parse(string json)
    {
        var o = JObject.Parse(json);
        var groups = new List<(string, IReadOnlyList<AppAction>)>();
        foreach (var g in (JArray?)o["groups"] ?? new JArray())
        {
            var name = (string?)g["group"] ?? "";
            var actions = new List<AppAction>();
            foreach (var a in (JArray?)g["actions"] ?? new JArray())
            {
                var combo = ParseKeys((string?)a["keys"])
                    ?? throw new InvalidDataException($"{(string?)o["app"]}: unknown keys '{(string?)a["keys"]}' for '{(string?)a["name"]}'.");
                actions.Add(new AppAction(name, (string?)a["name"] ?? "", combo, (string?)a["official"] ?? ""));
            }
            groups.Add((name, actions));
        }
        return new AppActionList((string?)o["app"] ?? "", o["bundleIds"]?.Values<string>().OfType<string>().ToList() ?? new(),
            o["sources"]?.Values<string>().OfType<string>().ToList() ?? new(), groups);
    }

    private static IReadOnlyList<AppActionList> LoadAll()
    {
        var asm = typeof(AppActions).Assembly;
        var lists = new List<AppActionList>();
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("actions/", StringComparison.Ordinal)).OrderBy(n => n))
        {
            try
            {
                using var s = asm.GetManifestResourceStream(name)!;
                using var r = new StreamReader(s);
                lists.Add(Parse(r.ReadToEnd()));
            }
            catch (Exception ex) { AppLog.Warn($"Couldn't read the action list {name}.", ex); }
        }
        return lists;
    }
}
