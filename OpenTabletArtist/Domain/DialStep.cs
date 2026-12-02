namespace OpenTabletArtist.Domain;

/// <summary>
/// V33 #267 (Digital Groceries, 2 Dec 2026: Dial 1 / Dial 2 on the 2025 Intuos Pro): a dial only reports whole clicks, and the driver
/// turns one click into 360 / clicks-per-turn degrees (15 on the PTK-670 / PTK-870: OpenTabletDriver WheelBindings). A step finer than
/// one click would press the keys several times for one click (5 deg on a 15 deg click = 3 presses), so on a dial every step is a whole
/// number of clicks, at least one. Rings and strips (null clicks) keep the step they are given.
/// </summary>
public static class DialStep
{
    /// <summary>The degrees of one click of a dial with <paramref name="clicksPerTurn"/> clicks.</summary>
    public static double ClickDegrees(int clicksPerTurn) => 360d / clicksPerTurn;

    /// <summary><paramref name="degrees"/> rounded to whole clicks, never under one click; unchanged when <paramref name="dialClicksPerTurn"/>
    /// is null (not a dial).</summary>
    public static double Snap(double degrees, int? dialClicksPerTurn)
    {
        if (dialClicksPerTurn is not > 0) return degrees;
        double click = ClickDegrees(dialClicksPerTurn.Value);
        return System.Math.Max(1, System.Math.Round(degrees / click)) * click;
    }
}
