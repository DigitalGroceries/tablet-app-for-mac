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
            list.Add(new Mask(x, y, w, h));
        }
        return list;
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
    }

    /// <summary>Copy the saved boxes to the file the pen reader watches.</summary>
    public static void Publish() => Publish(Load());

    private static void Publish(IReadOnlyList<Mask> masks)
    {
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
