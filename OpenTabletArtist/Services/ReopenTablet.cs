using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenTabletArtist.Services;

/// <summary>V33 build 12 (Digital Groceries 4 Dec 2026: after an import the app "restarted with my tablet connected and not Agent Ks as it
/// was before the import"): the tablet chosen in the app is noted just before the app restarts itself, and chosen again once after the
/// restart, plugged in or not. The note is this Mac's own ("backup." keys are never exported or imported) and counts for 5 minutes only,
/// so a later ordinary start goes by the usual choice (the plugged-in tablet first).</summary>
public static class ReopenTablet
{
    internal const string Key = "backup.reopenTablet";
    internal static readonly TimeSpan For = TimeSpan.FromMinutes(5);

    /// <summary>Note <paramref name="tablet"/> for the restart that follows.</summary>
    public static void Note(string? tablet)
    {
        if (string.IsNullOrWhiteSpace(tablet)) return;
        try { AppSettings.Set(Key, DateTime.UtcNow.Ticks + "|" + tablet); }
        catch (Exception ex) { AppLog.Warn("Couldn't note the tablet to reopen after the restart.", ex); }
    }

    /// <summary>The noted tablet when it is one of <paramref name="known"/> and the note is fresh; the note is then used up.
    /// A stale note is removed; a fresh one for a tablet not listed yet waits for the next list.</summary>
    public static string? Take(IEnumerable<string> known)
    {
        string? raw;
        try { raw = AppSettings.Get(Key); } catch { return null; }
        if (string.IsNullOrEmpty(raw)) return null;
        var bar = raw.IndexOf('|');
        if (bar <= 0 || !long.TryParse(raw[..bar], out var ticks) || DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc) > For)
        {
            Forget();
            return null;
        }
        var name = raw[(bar + 1)..];
        if (!known.Any(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase))) return null;
        Forget();
        AppLog.Info($"Restart: {name} chosen again, as before the restart.");
        return name;
    }

    private static void Forget()
    {
        try { AppSettings.Remove(Key); } catch (Exception ex) { AppLog.Warn("Couldn't clear the reopen note.", ex); }
    }
}
