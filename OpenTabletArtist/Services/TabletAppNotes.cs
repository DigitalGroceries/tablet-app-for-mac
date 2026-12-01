using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenTabletArtist.Services;

/// <summary>
/// V32 (TASKS #265, Digital Groceries 1 Dec 2026, about "Forget this tablet" / "Reset": "Well thats the real BUG"). A tablet's
/// settings live in two places: the driver's profile and the app's own notes in its settings file (the button order from "Set up
/// my buttons" and the "already asked" mark, Touch Ring modes, keys turned Off, display choices, manual pressure, extra pens,
/// dismissed notices ...). Until Version 31 Forget / Reset removed only the driver's profile, so the tablet was not really back
/// at its defaults, though the button promises "its saved settings" are removed, and "Set up your buttons?" never came again.
/// This removes the app's own notes for one tablet too.
/// </summary>
public static class TabletAppNotes
{
    /// <summary>True when <paramref name="key"/> is one of the app's notes for <paramref name="tablet"/>: a key of the form
    /// "Prefix:{tablet}" or "Prefix:{tablet}:..." - the tablet's name as a whole part, so "Wacom PTK-440" never matches
    /// "Wacom PTK-4400".</summary>
    public static bool IsNoteFor(string key, string tablet)
    {
        if (string.IsNullOrEmpty(tablet)) return false;
        int at = key.IndexOf(':' + tablet, StringComparison.Ordinal);
        while (at >= 0)
        {
            int end = at + 1 + tablet.Length;
            if (end == key.Length || key[end] == ':') return true;
            at = key.IndexOf(':' + tablet, at + 1, StringComparison.Ordinal);
        }
        return false;
    }

    /// <summary>Removes every app note for <paramref name="tablet"/> and returns the keys removed (for the log).</summary>
    public static IReadOnlyList<string> Forget(string tablet)
    {
        var keys = AppSettings.Keys("").Where(k => IsNoteFor(k, tablet)).ToList();
        foreach (var k in keys) AppSettings.Remove(k);
        AppLog.Info($"Forget/Reset {tablet}: removed {keys.Count} app note(s): {string.Join(", ", keys.Select(k => k.Split(':')[0]).Distinct())}");
        return keys;
    }
}
