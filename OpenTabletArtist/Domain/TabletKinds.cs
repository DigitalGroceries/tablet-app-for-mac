using System.Text.RegularExpressions;

namespace OpenTabletArtist.Domain;

/// <summary>
/// V32 (Digital Groceries' test, 1 Dec 2026, and GitHub issue #126 / TASKS #258 d): which tablets have no screen of their own.
/// Calibration lines the pointer up with the pen tip on a pen display; on a tablet without a screen (Intuos, Bamboo,
/// Graphire, One by Wacom) the pointer always follows the pen, so there is nothing to line up and no way to aim at a
/// target without seeing the pointer. Only Wacom model codes known to be screenless count; anything else (pen displays
/// DT…/PL…, other brands, unknown names) keeps the pen-display behaviour.
/// </summary>
public static partial class TabletKinds
{
    [GeneratedRegex(@"\b(CT[CEFHKL]|ET|FT|GD|XD|MTE|PTH|PTK|PTZ)-\d", RegexOptions.IgnoreCase)]
    private static partial Regex ScreenlessWacom();

    /// <summary>True for a Wacom tablet without a screen, judged from its name (e.g. "Wacom PTK-440", "Wacom PTH-860").</summary>
    public static bool IsScreenless(string? tabletName) =>
        !string.IsNullOrWhiteSpace(tabletName) && tabletName.Contains("Wacom", System.StringComparison.OrdinalIgnoreCase)
        && ScreenlessWacom().IsMatch(tabletName);
}
