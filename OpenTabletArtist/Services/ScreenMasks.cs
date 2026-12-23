using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using OpenTabletArtist.Domain;

namespace OpenTabletArtist.Services;

/// <summary>
/// Boxes on the screen map that the pen must not enter. Saved with the app, and copied to a small file
/// the pen reader watches. The file path matches the one in MacOSAbsolutePointer.
/// </summary>
public static class ScreenMasks
{
    public const string Key = "ScreenMasks";
    public const double MinSize = 8;
    /// <summary>The size test build 3a5 gave every new box (64 screen pixels): too small to see or grab on the map.</summary>
    public const double OldDotSize = 64;

    public static string FilePath { get; } =
        Path.Combine(Path.GetTempPath(), "OpenTabletArtist", "screen-masks");

    public readonly record struct Mask(double X, double Y, double Width, double Height);

    public static IReadOnlyList<Mask> Load()
    {
        var text = AppSettings.Get(Key);
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<Mask>();
        var list = new List<Mask>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 4) continue;
            if (!double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) continue;
            if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)) continue;
            if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var w)) continue;
            if (!double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var h)) continue;
            if (w < MinSize || h < MinSize) continue;
            // 19 Dec 2026: test build 3a5 made every right-click a 64 x 64 box, a dot nobody could grab; those are dropped.
            // 22 Dec 2026 (Briel, PTH-460: "I found it hard to make them smaller"): only the exact 64 x 64 dots go;
            // a smaller patch made by hand is kept (it used to vanish on the next redraw and after a restart).
            if (IsOldDot(w, h)) continue;
            list.Add(new Mask(x, y, w, h));
        }
        return list;
    }

    /// <summary>Digital Groceries 19 Dec 2026 (test build 3a5: "Restore factory settings or Revert to default or Command+Z or Undo does
    /// not change the masking orange squares"): the boxes as one text, so Undo can keep them with each settings step.</summary>
    internal static bool IsTestRun() =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OTA_APPDATA"))
        || Environment.GetEnvironmentVariable("OTA_UNDER_TEST") == "1"
        || PermissionReset.IsTestProcess();

    /// <summary>A box exactly the size test build 3a5 gave every right-click (64 x 64), not a box a user sized by hand.</summary>
    internal static bool IsOldDot(double w, double h) =>
        Math.Abs(w - OldDotSize) < 0.001 && Math.Abs(h - OldDotSize) < 0.001;

    public static string Raw() => AppSettings.Get(Key) ?? "";

    /// <summary>Put the boxes back from <see cref="Raw"/> text (Undo / Redo), or clear them with "" (Revert to default, factory).</summary>
    public static void SetRaw(string raw, [System.Runtime.CompilerServices.CallerMemberName] string why = "")
    {
        if (raw == Raw()) return;
        // 19 Dec 2026 (Digital Groceries' 3a10 test: all four patches were gone and nothing in the log said why): every change is logged.
        AppLog.Info($"Screen patches: {Count(Raw())} -> {Count(raw)} ({why}).");
        if (raw.Length == 0) AppSettings.Remove(Key); else AppSettings.Set(Key, raw);
        Publish(Load());
        Changed?.Invoke();
    }

    private static int Count(string raw) => raw.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>V36 item 38 (user Briel, 22 Dec 2026: "Maybe the ability of entering numeric values for size and position of the patches
    /// could work?"): the patch chosen on the Mapping drawing (index into Load()), or -1. Its numbers show in the Chosen patch boxes.</summary>
    public static int Chosen
    {
        get => _chosen;
        set { if (_chosen == value) return; _chosen = value; ChosenChanged?.Invoke(); }
    }
    private static int _chosen = -1;
    public static event Action? ChosenChanged;

    /// <summary>V36 item 48 M2 (the owner's test 23 Dec 2026: "Selected patch should be able to be moved and repositioned with the keyboard arrow
    /// keys 1 pixelper click or 10 pixels per click if Shift+arrow key are held together"): the patch moved by (dx, dy) screen pixels, kept
    /// inside the mapped screen, its size unchanged (pure, unit-tested).</summary>
    public static Mask Nudge(Mask m, Avalonia.Rect frame, double dx, double dy) =>
        m with { X = Math.Clamp(m.X + dx, frame.X, Math.Max(frame.X, frame.Right - m.Width)),
                 Y = Math.Clamp(m.Y + dy, frame.Y, Math.Max(frame.Y, frame.Bottom - m.Height)) };

    /// <summary>V36 item 48 M1 (the owner's test 23 Dec 2026: "Adding any value by keyboard should be equal to right mouse click creating a new
    /// patch"): which patch a typed X / Y / Width / Height goes to. The chosen one; else, when patches exist but none is chosen, the last one
    /// added; else a new patch the size a right-click makes (a quarter of the screen's shorter side) in the middle of the mapped screen.
    /// Pure: returns the list to save (with the new patch, if one was made) and the index to edit.</summary>
    public static (List<Mask> List, int Index, bool Created) TypingTarget(IReadOnlyList<Mask> masks, int chosen, Avalonia.Rect frame)
    {
        var list = new List<Mask>(masks);
        if (chosen >= 0 && chosen < list.Count) return (list, chosen, false);
        if (list.Count > 0) return (list, list.Count - 1, false);
        double size = Math.Max(MinSize, Math.Min(frame.Width, frame.Height) / 4.0);
        list.Add(new Mask(frame.X + (frame.Width - size) / 2, frame.Y + (frame.Height - size) / 2, size, size));
        return (list, list.Count - 1, true);
    }

    /// <summary>Replace patch <paramref name="index"/> with <paramref name="m"/> as one hand edit (one Undo step); false when out of range.</summary>
    public static bool Replace(int index, Mask m)
    {
        var list = new List<Mask>(Load());
        if (index < 0 || index >= list.Count) return false;
        var before = Raw();
        list[index] = m;
        SaveEdit(list, before);
        return true;
    }

    /// <summary>Remove patch <paramref name="index"/> as one hand edit; nothing is chosen afterwards.</summary>
    public static bool Remove(int index)
    {
        var list = new List<Mask>(Load());
        if (index < 0 || index >= list.Count) return false;
        var before = Raw();
        list.RemoveAt(index);
        SaveEdit(list, before);
        Chosen = -1;
        return true;
    }

    /// <summary>The boxes changed (drawn again by the screens drawing).</summary>
    public static event Action? Changed;

    /// <summary>Set by the session: a box was added, moved, resized or removed by hand; <c>before</c> is the text before it.</summary>
    public static Action<string>? Edited { get; set; }

    /// <summary>A hand edit: save, and give Undo the state before it.</summary>
    public static void SaveEdit(IReadOnlyList<Mask> masks, string before)
    {
        Save(masks);
        if (Raw() != before) AppLog.Info($"Screen patches: {Count(before)} -> {masks.Count} (changed by hand).");
        if (Raw() != before) Edited?.Invoke(before);
    }

    public static void Save(IReadOnlyList<Mask> masks)
    {
        var sb = new StringBuilder();
        foreach (var m in masks)
            sb.Append(m.X.ToString("G9", CultureInfo.InvariantCulture)).Append(' ')
              .Append(m.Y.ToString("G9", CultureInfo.InvariantCulture)).Append(' ')
              .Append(m.Width.ToString("G9", CultureInfo.InvariantCulture)).Append(' ')
              .Append(m.Height.ToString("G9", CultureInfo.InvariantCulture)).Append('\n');
        AppSettings.Set(Key, sb.ToString());
        Publish(masks);
        Changed?.Invoke();
    }

    /// <summary>Copy the saved boxes to the file the pen reader watches.</summary>
    public static void Publish() => Publish(Load());

    private static void Publish(IReadOnlyList<Mask> masks)
    {
        // 19 Dec 2026: the file sits in the user's temp folder, which a test run shares with the real app's driver: a test must
        // never change the boxes the artist's pen is kept out of.
        if (IsTestRun()) return;
        try
        {
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            foreach (var m in masks)
                sb.Append(m.X.ToString("G9", CultureInfo.InvariantCulture)).Append(' ')
                  .Append(m.Y.ToString("G9", CultureInfo.InvariantCulture)).Append(' ')
                  .Append(m.Width.ToString("G9", CultureInfo.InvariantCulture)).Append(' ')
                  .Append(m.Height.ToString("G9", CultureInfo.InvariantCulture)).Append('\n');
            File.WriteAllText(FilePath, sb.ToString());
        }
        catch (Exception e)
        {
            AppLog.Warn("Screen masks: the pen reader was not told.", e);
        }
    }
}
