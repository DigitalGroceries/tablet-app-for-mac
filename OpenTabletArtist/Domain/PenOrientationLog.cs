using System;
using System.Globalization;
using System.Threading;

namespace OpenTabletArtist.Domain;

/// <summary>V36 item 24 step 3 (task list item 24 (d): "the readouts in the diagnostic file"): what the pen last reported for tilt and barrel
/// rotation, kept while the app runs so a diagnostic file shows whether a user's pen sends tilt and rotation at all.</summary>
public static class PenOrientationLog
{
    private sealed record State(bool HasTilt, double Azimuth, double Altitude, double? Rotation, bool EverTilt, bool EverRotation, long Samples,
        double RotationMin, double RotationMax);

    private static State _s = new(false, 0, 0, null, false, false, 0, double.NaN, double.NaN);

    public static void Record(bool hasTilt, double azimuth, double altitude, double? rotation)
    {
        State old, now;
        do
        {
            old = _s;
            var min = rotation is { } r1 ? (double.IsNaN(old.RotationMin) ? r1 : Math.Min(old.RotationMin, r1)) : old.RotationMin;
            var max = rotation is { } r2 ? (double.IsNaN(old.RotationMax) ? r2 : Math.Max(old.RotationMax, r2)) : old.RotationMax;
            now = new State(hasTilt, azimuth, altitude, rotation, old.EverTilt || hasTilt, old.EverRotation || rotation != null, old.Samples + 1, min, max);
        } while (Interlocked.CompareExchange(ref _s, now, old) != old);
    }

    public static void Reset() => _s = new(false, 0, 0, null, false, false, 0, double.NaN, double.NaN);

    /// <summary>The diagnostic summary's lines (no heading).</summary>
    public static string Text()
    {
        var s = _s;
        var c = CultureInfo.InvariantCulture;
        if (s.Samples == 0) return "  No pen reports since the app started.";
        var last = s.HasTilt
            ? string.Format(c, "  Last report: direction {0:0}°, tilt {1:0}° (90° = upright)", s.Azimuth, s.Altitude)
            : "  Last report: no tilt";
        last += s.Rotation is { } r ? string.Format(c, ", rotation {0:0}°", r) : ", rotation —";
        var seen = string.Format(c, "  Since the app started ({0} reports): tilt {1}, barrel rotation {2}", s.Samples,
            s.EverTilt ? "seen" : "never seen", s.EverRotation ? string.Format(c, "seen ({0:0}° to {1:0}°)", s.RotationMin, s.RotationMax) : "never seen");
        return last + Environment.NewLine + seen;
    }
}
