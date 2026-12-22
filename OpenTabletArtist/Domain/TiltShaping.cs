using System;
using System.Numerics;

namespace OpenTabletArtist.Domain;

/// <summary>V36 item 24 step 2 (Digital Groceries 21 Dec 2026, the owner's edited Tilt &amp; rotation picture: "Tilt sensitivity",
/// "Tilt offset" with "Use how I hold the pen", "Rotation offset"). Shapes the pen's tilt and barrel rotation before apps see them.
/// Shared by the app (tests, live preview) and the Pen Dynamics filter in the driver.</summary>
public readonly record struct TiltShape(double Sensitivity, double OffsetX, double OffsetY, double RotationOffset)
{
    public const double MinSensitivity = 0.5, MaxSensitivity = 2.0;
    public const double MaxOffset = 60;           // degrees of tilt the offset may take away
    public const double MaxTilt = 90;

    public static TiltShape Default => new(1, 0, 0, 0);

    public bool IsDefault => Math.Abs(Sensitivity - 1) < 1e-6 && OffsetX == 0 && OffsetY == 0 && RotationOffset == 0;

    /// <summary>How far (degrees) the resting hold is taken away.</summary>
    public double OffsetAmount => Math.Sqrt(OffsetX * OffsetX + OffsetY * OffsetY);

    /// <summary>The same offset direction with a new amount (the Tilt offset slider). With no direction yet, "toward you" (+Y).</summary>
    public TiltShape WithOffsetAmount(double degrees)
    {
        degrees = Math.Clamp(degrees, 0, MaxOffset);
        var len = OffsetAmount;
        var (ux, uy) = len > 1e-6 ? (OffsetX / len, OffsetY / len) : (0.0, 1.0);
        return this with { OffsetX = ux * degrees, OffsetY = uy * degrees };
    }

    /// <summary>"Use how I hold the pen": the pen's present tilt becomes upright.</summary>
    public TiltShape WithHold(Vector2 tilt)
    {
        var x = (double)tilt.X; var y = (double)tilt.Y;
        var len = Math.Sqrt(x * x + y * y);
        if (len > MaxOffset) { x *= MaxOffset / len; y *= MaxOffset / len; }
        return this with { OffsetX = Math.Round(x, 1), OffsetY = Math.Round(y, 1) };
    }

    /// <summary>The tilt apps receive: the resting hold taken away, then scaled by the sensitivity, each axis kept within ±90°.</summary>
    public Vector2 Apply(Vector2 tilt)
    {
        var s = Math.Clamp(Sensitivity, MinSensitivity, MaxSensitivity);
        var x = Math.Clamp((tilt.X - OffsetX) * s, -MaxTilt, MaxTilt);
        var y = Math.Clamp((tilt.Y - OffsetY) * s, -MaxTilt, MaxTilt);
        return new Vector2((float)x, (float)y);
    }

    /// <summary>The raw rotation apps receive: turned by <see cref="RotationOffset"/> degrees and wrapped inside the pen's range.</summary>
    public int ApplyRotation(int raw, int min, int max)
    {
        var range = max - min;
        if (range <= 0 || RotationOffset == 0) return raw;
        var shifted = raw - min + RotationOffset / 360.0 * range;
        shifted = ((shifted % range) + range) % range;
        return min + (int)Math.Round(shifted) % range;
    }

    /// <summary>Degrees (0-360) with the offset added, for the live readout.</summary>
    public double ApplyRotationDegrees(double degrees) => ((degrees + RotationOffset) % 360 + 360) % 360;
}
