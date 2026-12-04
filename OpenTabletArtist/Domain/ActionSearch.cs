using System;
using System.Collections.Generic;
using System.Linq;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.Domain;

/// <summary>
/// V33 #293 (Digital Groceries 3 Dec 2026: "Can you add a search option in that menu that is smart enough to understand what action or
/// tool the user looks for, similar to the Home page search?"): finds actions in an application's list from the user's own words.
/// Like the Home search, case and accents don't matter and a word may be the start of a longer one ("eye" finds Eyedropper). On top of
/// that it knows other words for the same thing ("colour picker" finds Eyedropper, "bigger brush" finds Increase Brush Size) and
/// forgives a small typo ("eyedroper"). Little words ("the", "make", "my") are ignored. Best matches first: the most words found,
/// then the closest kind of match, then the list's own order.
/// </summary>
public static class ActionSearch
{
    public const int MaxResults = 12;

    /// <summary>Words that say nothing about the action.</summary>
    static readonly HashSet<string> Ignored = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "to", "of", "my", "for", "and", "with", "it", "this", "that", "i", "want", "please", "canvas",
        "make", "set", "use", "get", "do", "does", "tool", "button", "key", "action", "shortcut",
    };

    /// <summary>A word the user may type → words the lists use for the same thing.</summary>
    static readonly Dictionary<string, string[]> Also = new(StringComparer.Ordinal)
    {
        ["colour"] = new[] { "color", "colors" }, ["colours"] = new[] { "color", "colors" },
        ["picker"] = new[] { "eyedropper" }, ["pipette"] = new[] { "eyedropper" }, ["dropper"] = new[] { "eyedropper" },
        ["sample"] = new[] { "eyedropper" }, ["sampler"] = new[] { "eyedropper" }, ["pick"] = new[] { "eyedropper" },
        ["bigger"] = new[] { "increase" }, ["larger"] = new[] { "increase" }, ["grow"] = new[] { "increase" },
        ["enlarge"] = new[] { "increase" }, ["more"] = new[] { "increase" }, ["raise"] = new[] { "increase" }, ["up"] = new[] { "increase" },
        ["smaller"] = new[] { "decrease" }, ["shrink"] = new[] { "decrease" }, ["less"] = new[] { "decrease" },
        ["reduce"] = new[] { "decrease" }, ["lower"] = new[] { "decrease" }, ["down"] = new[] { "decrease" },
        ["rubber"] = new[] { "eraser" }, ["erase"] = new[] { "eraser" }, ["eraser"] = new[] { "erase" },
        ["paint"] = new[] { "brush", "paintbrush" }, ["painting"] = new[] { "brush", "paintbrush" },
        ["draw"] = new[] { "brush", "pencil", "pen" }, ["sketch"] = new[] { "pencil", "brush" },
        ["pan"] = new[] { "hand" }, ["magnify"] = new[] { "zoom" }, ["magnifier"] = new[] { "zoom" }, ["closer"] = new[] { "zoom" },
        ["start"] = new[] { "play" }, ["begin"] = new[] { "play", "beginning" }, ["pause"] = new[] { "stop" },
        ["rec"] = new[] { "record" }, ["recording"] = new[] { "record" },
        ["back"] = new[] { "undo" }, ["oops"] = new[] { "undo" }, ["revert"] = new[] { "undo" }, ["again"] = new[] { "redo", "again" },
        ["duplicate"] = new[] { "copy", "duplicate" }, ["clone"] = new[] { "clone", "copy" },
        ["text"] = new[] { "type" }, ["letters"] = new[] { "type" }, ["words"] = new[] { "type" }, ["font"] = new[] { "type" },
        ["turn"] = new[] { "rotate" }, ["spin"] = new[] { "rotate" }, ["rotation"] = new[] { "rotate" },
        ["mirror"] = new[] { "reflect", "flip" }, ["flip"] = new[] { "reflect", "flip" },
        ["bucket"] = new[] { "fill", "bucket" }, ["heal"] = new[] { "healing" }, ["repair"] = new[] { "healing" },
        ["lighten"] = new[] { "dodge" }, ["darken"] = new[] { "burn" },
        ["fullscreen"] = new[] { "screen" }, ["panels"] = new[] { "panels", "palettes" },
        ["loop"] = new[] { "cycle", "loop" }, ["metronome"] = new[] { "metronome", "click" },
        ["hardness"] = new[] { "hardness" }, ["soft"] = new[] { "decrease hardness" }, ["softer"] = new[] { "decrease hardness" },
        ["harder"] = new[] { "increase hardness" }, ["hard"] = new[] { "increase hardness" }, ["deselect"] = new[] { "deselect" }, ["unselect"] = new[] { "deselect" },
        ["swap"] = new[] { "switch", "swap", "toggle" }, ["switch"] = new[] { "switch", "swap", "toggle" },
        ["ink"] = new[] { "color", "colors" }, ["foreground"] = new[] { "colors" }, ["background"] = new[] { "colors" },
    };

    /// <summary>Several words that mean one thing, read as that thing before the words are split.</summary>
    static readonly (string Phrase, string Means)[] Phrases =
    {
        ("colour picker", "eyedropper"), ("color picker", "eyedropper"), ("colour sampler", "eyedropper"), ("color sampler", "eyedropper"),
        ("pick colour", "eyedropper"), ("pick color", "eyedropper"), ("pick a colour", "eyedropper"), ("pick a color", "eyedropper"),
        ("full screen", "screen"), ("go back", "undo"), ("step back", "undo"), ("magic eraser", "eraser"),
    };

    /// <summary>The actions of <paramref name="list"/> that match <paramref name="query"/>, best first.</summary>
    public static IReadOnlyList<AppAction> Find(string? query, AppActionList? list)
    {
        if (list == null) return Array.Empty<AppAction>();
        var folded = " " + SettingSearch.Fold(query ?? "") + " ";
        foreach (var (phrase, means) in Phrases) folded = folded.Replace(" " + phrase + " ", " " + means + " ");
        var words = folded.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(Clean).Where(w => w.Length > 0 && !Ignored.Contains(w)).Distinct().ToList();
        if (words.Count == 0) return Array.Empty<AppAction>();
        int need = words.Count == 1 ? 1 : words.Count / 2;   // more words: half of them are enough; the best matches still come first

        var typed = SettingSearch.Fold(query ?? "").Trim();
        var hits = new List<(int Found, int Rank, int Order, AppAction Action)>();
        int order = 0;
        foreach (var a in list.All)
        {
            var hay = SettingSearch.Fold($"{a.Name} {a.Official} {a.Group}")
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(Clean).Where(w => w.Length > 0).ToArray();
            int found = 0, rank = 0;
            foreach (var w in words)
            {
                int r = Best(w, hay);
                if (r < 0) continue;
                found++;
                rank += r;
            }
            if (found >= need) hits.Add((found, rank, SettingSearch.Fold(a.Name).Trim() == typed ? -1 : order, a));   // V33 #317: the action's own name typed in full comes first, even in a list of hundreds
            order++;
        }
        return hits.OrderByDescending(h => h.Found).ThenBy(h => h.Rank).ThenBy(h => h.Order)
            .Select(h => h.Action).Take(MaxResults).ToList();
    }

    static string Clean(string w) => new(w.Where(char.IsLetterOrDigit).ToArray());

    /// <summary>How well one typed word matches the action's words: 0 a word starts with it, 1 another word (or words, all present) for it, 2 a word holds
    /// it, 3 a small typo; -1 no match.</summary>
    static int Best(string w, string[] hay)
    {
        if (hay.Any(h => h.StartsWith(w, StringComparison.Ordinal))) return 0;
        if (Also.TryGetValue(w, out var others)
            && others.Any(o => o.Split(' ').All(part => hay.Any(h => h.StartsWith(part, StringComparison.Ordinal))))) return 0;   // V33 #317: the word the user means counts as much as the word typed, so with the full lists "start" still finds Play first
        if (w.Length >= 3 && hay.Any(h => h.Contains(w, StringComparison.Ordinal))) return 2;
        if (w.Length >= 4)
        {
            int max = w.Length >= 7 ? 2 : 1;
            if (hay.Any(h => Math.Abs(h.Length - w.Length) <= max && Distance(w, h) <= max)) return 3;
        }
        return -1;
    }

    /// <summary>Letters to add, drop or change to turn one word into the other.</summary>
    internal static int Distance(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}
