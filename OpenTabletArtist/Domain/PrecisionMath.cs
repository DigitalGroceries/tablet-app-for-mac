using System;
using System.Numerics;

namespace OpenTabletArtist.Domain;

/// <summary>V36 item 23 (a forum user's request passed on by Digital Groceries 21 Dec 2026: "Does it have any options for setting one or more
/// precision modes? ... I have a number of AutoHotKey shortcuts set up to change how large the precision mode size is"): while precision mode is
/// on, the pen moves the pointer N times more finely around the spot where it was switched on, as in Wacom's driver. Shared by the app and the
/// driver plugin.</summary>
public static class PrecisionMath
{
    public const float MinFactor = 1.5f, MaxFactor = 16f, DefaultFactor = 4f;

    public static float ClampFactor(float factor) => float.IsFinite(factor) ? Math.Clamp(factor, MinFactor, MaxFactor) : DefaultFactor;

    /// <summary>The position the rest of the driver sees: <paramref name="anchor"/> (where the pointer was when precision mode came on) plus the
    /// pen's movement since then (<paramref name="pen"/> - <paramref name="origin"/>) divided by <paramref name="factor"/>.</summary>
    public static Vector2 Apply(Vector2 anchor, Vector2 origin, Vector2 pen, float factor) => anchor + (pen - origin) / ClampFactor(factor);

    /// <summary>"Hold", "Toggle": how the button works.</summary>
    public static bool IsToggle(string? how) => string.Equals(how, "Toggle", StringComparison.OrdinalIgnoreCase);
}
