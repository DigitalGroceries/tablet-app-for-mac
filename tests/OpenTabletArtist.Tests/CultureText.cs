using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 44b (Grok Bot's review, 22 Dec 2026): the app shows numbers in the Mac's own number format (25,4 mm on a Mac set to a comma),
/// so a test's expected text is written with a point and turned into that format here, the same way the UI tests do it (b437e31).
/// Only a point between two digits changes; "16:10" or "x 1.0 in" keep everything else.</summary>
internal static class CultureText
{
    public static string L(string invariantText) =>
        Regex.Replace(invariantText, @"(?<=\d)\.(?=\d)", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator);
}
