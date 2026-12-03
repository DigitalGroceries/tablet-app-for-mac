using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenTabletArtist.Domain;

/// <summary>Two actions that undo each other, for a ring's two directions: clockwise does <see cref="Clockwise"/>, anticlockwise
/// <see cref="Anticlockwise"/>. <see cref="Name"/> is what the mode is called ("Brush Size", "Zoom").</summary>
public sealed record ActionPair(string Group, string Name, AppAction Clockwise, AppAction Anticlockwise);

/// <summary>
/// V33 #303 (Digital Groceries 3 Dec 2026: "The Touch Ring Centre Toggle button and the Touch ring should have the same functionality as
/// the ExpressKeys so any app can be easily setup the same way."): a ring turns two ways, so one pick gives both directions. The pairs
/// are found in an application's own list by their names: "Increase Brush Size" / "Decrease Brush Size", "Zoom In" / "Zoom Out",
/// "Next Marker" / "Previous Marker", "Redo" / "Undo"... Clockwise is the "more, in, next, forward" one, as on Wacom's own ring.
/// </summary>
public static class ActionPairs
{
    /// <summary>Word pairs, clockwise word first.</summary>
    static readonly (string Cw, string Ccw)[] Words =
    {
        ("Increase", "Decrease"), ("Bigger", "Smaller"), ("Harder", "Softer"), ("In", "Out"), ("Next", "Previous"),
        ("Forward", "Rewind"), ("Forward", "Backward"), ("Right", "Left"), ("Up", "Down"), ("Redo", "Undo"),
        ("Bring Forward", "Send Backward"), ("Bring to Front", "Send to Back"),
    };

    /// <summary>Every pair in the list, in the list's order (each action in one pair at most).</summary>
    public static IReadOnlyList<ActionPair> For(AppActionList? list)
    {
        if (list == null) return Array.Empty<ActionPair>();
        var all = list.All.ToList();
        var used = new HashSet<AppAction>();
        var pairs = new List<ActionPair>();
        foreach (var a in all)
        {
            if (used.Contains(a) || a.Name.Contains("on/off", StringComparison.OrdinalIgnoreCase)) continue;   // switches aren't opposites
            foreach (var (cw, ccw) in Words)
            {
                if (Partner(a.Name, cw, ccw) is { } other && all.FirstOrDefault(x => !used.Contains(x) && x != a && Same(x.Name, other)) is { } b)
                {
                    pairs.Add(new ActionPair(a.Group, NameOf(a.Name, b.Name, cw), a, b));
                    used.Add(a); used.Add(b);
                    break;
                }
                if (Partner(a.Name, ccw, cw) is { } other2 && all.FirstOrDefault(x => !used.Contains(x) && x != a && Same(x.Name, other2)) is { } c)
                {
                    pairs.Add(new ActionPair(a.Group, NameOf(c.Name, a.Name, cw), c, a));
                    used.Add(a); used.Add(c);
                    break;
                }
            }
        }
        return pairs;
    }

    /// <summary>The pair an action belongs to, or null.</summary>
    public static ActionPair? Of(AppActionList? list, AppAction action) =>
        For(list).FirstOrDefault(p => p.Clockwise == action || p.Anticlockwise == action);

    /// <summary>A list made of the pairs (each pair one entry named after the pair, with both shortcuts in its description), so the
    /// same search finds them; <see cref="FromEntry"/> turns a found entry back into its pair.</summary>
    public static AppActionList AsList(AppActionList list)
    {
        var pairs = For(list);
        var groups = pairs.GroupBy(p => p.Group).Select(g => (g.Key, (IReadOnlyList<AppAction>)g.Select(Entry).ToList())).ToList();
        return new AppActionList(list.App, list.BundleIds, list.Sources, groups);
    }

    static AppAction Entry(ActionPair p) =>
        new(p.Group, p.Name, p.Clockwise.Combo, $"{p.Clockwise.Name} / {p.Anticlockwise.Name} ({p.Clockwise.Official} / {p.Anticlockwise.Official})");

    /// <summary>V33 #303 (Digital Groceries' build 6 pictures showed "Marker (⌥.)" and "Track (Down)", half of each pair): the line a pair
    /// is listed under, with both halves and both keys: "Next Marker / Previous Marker   (⌥. / ⌥,)".</summary>
    public static string Label(ActionPair p) =>
        $"{p.Clockwise.Name} / {p.Anticlockwise.Name}   ({AuxKeyBinding.DescribeCombo(p.Clockwise.Combo)} / {AuxKeyBinding.DescribeCombo(p.Anticlockwise.Combo)})";

    public static ActionPair? FromEntry(AppActionList list, AppAction entry) =>
        For(list).FirstOrDefault(p => p.Group == entry.Group && p.Name == entry.Name && p.Clockwise.Combo == entry.Combo);

    /// <summary>The name with the word <paramref name="from"/> swapped for <paramref name="to"/>, or null when it has no such word.</summary>
    static string? Partner(string name, string from, string to)
    {
        var words = $" {name} ";
        var at = words.IndexOf($" {from} ", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return null;
        return (words[..at] + " " + to + " " + words[(at + from.Length + 2)..]).Trim();
    }

    static readonly HashSet<string> Weak = new(StringComparer.OrdinalIgnoreCase) { "Tool", "Fast", "Go to", "Bring", "Send" };

    static bool Same(string a, string b) => string.Equals(Norm(a), Norm(b), StringComparison.OrdinalIgnoreCase);
    static string Norm(string s) => string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>"Increase Brush Size" + "Decrease Brush Size" → "Brush Size"; "Zoom In" + "Zoom Out" → "Zoom"; when little is left
    /// ("Redo" / "Undo", "Forward one bar"), both names: "Redo / Undo".</summary>
    static string NameOf(string cw, string ccw, string cwWord)
    {
        var rest = Norm((" " + cw + " ").Replace(" " + cwWord + " ", " ", StringComparison.OrdinalIgnoreCase));
        bool meaningful = rest.Length >= 3 && char.IsUpper(rest[0]) && !Weak.Contains(rest);
        return meaningful ? rest : $"{cw} / {ccw}";
    }
}
