using OpenTabletArtist.Domain;
using Xunit;

using static OpenTabletArtist.Tests.CultureText;

namespace OpenTabletArtist.Tests;

/// <summary>
/// Measurements carry both units, everywhere they are printed (#mapping-units).
/// </summary>
///
/// <remarks>
/// <para>
/// The mapping tab used to have a metric/imperial toggle: the artist set a switch in order to read a
/// number, and the answer then depended on how they had left that switch on some other visit. A
/// tablet's spec sheet is quoted in one unit and the display it maps to in the other, so whichever way
/// the toggle sat, half the comparisons needed it flipped.
/// </para>
/// <para>
/// The About tab had always printed both. This is here because those were two separate
/// implementations of the same sentence, and had already diverged — one showed inches to two decimals,
/// the other to one — which is what a shared formatter and a test are for.
/// </para>
/// </remarks>
public class MeasurementFormatTests
{
    /// <summary>A length reads in millimetres, with inches after it.</summary>
    [Theory]
    [InlineData(25.4, "25.4 mm  (1.0 in)")]
    [InlineData(269, "269 mm  (10.6 in)")]
    [InlineData(0, "0 mm  (0.0 in)")]
    public void ALengthCarriesBothUnits(double mm, string expected) =>
        Assert.Equal(L(expected), Plain(TabletAboutInfo.FormatLength(mm)));

    /// <summary>#251 S4: the no-break spaces read as plain spaces here; the wrap test below checks them.</summary>
    private static string Plain(string s) => s.Replace(TabletAboutInfo.Nb, " ");

    /// <summary>And a size does the same for the pair, without repeating the units.</summary>
    /// <remarks>
    /// One "mm" and one "in" for two numbers: "269 mm × 168 mm (10.6 in × 6.6 in)" is the same fact
    /// said four times.
    /// </remarks>
    [Fact]
    public void ASizeCarriesBothUnitsOnce()
    {
        Assert.Equal(L("269 × 168 mm  (10.6 × 6.6 in)"), Plain(TabletAboutInfo.FormatSize(269, 168)));
    }

    /// <summary>#251 S4: "157,5 × 98,4 mm (6,2 × 3,9 in)" wrapped with "in)" alone on the next line. The only
    /// ordinary space left is the one between the mm figure and the brackets, so that is the only place a line can break.</summary>
    [Fact]
    public void ASizeWrapsOnlyBeforeTheInches()
    {
        var s = TabletAboutInfo.FormatSize(157.5, 98.4);
        Assert.Equal(new[] { L("157.5\u00A0×\u00A098.4\u00A0mm"), L("(6.2\u00A0×\u00A03.9\u00A0in)") },
            s.Split(' ', System.StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(2, TabletAboutInfo.FormatLength(185.7).Split(' ', System.StringSplitOptions.RemoveEmptyEntries).Length);
    }

    /// <summary>#251 S3: one decimal sign everywhere on the Mapping tab - the user's own. A comma-decimal user saw
    /// "100.0" in the Size box beside "100,0%" and "157,5 × 98,4 mm" in the table.</summary>
    [Fact]
    public void TheSizeBoxUsesTheSameDecimalSignAsTheTable()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal("100,0", TypedValue.Format(100, 1));
            Assert.StartsWith("157,5", TabletAboutInfo.FormatSize(157.5, 98.4));
            Assert.True(TypedValue.TryParse("57,5", 10, 100, 1, out var v) && v == 57.5);
            Assert.True(TypedValue.TryParse("57.5", 10, 100, 1, out v) && v == 57.5);
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("en-GB");
            Assert.Equal(L("100.0"), TypedValue.Format(100, 1));
            Assert.StartsWith(L("157.5"), TabletAboutInfo.FormatSize(157.5, 98.4));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    /// <summary>
    /// Millimetres keep a tenth; inches keep a tenth too, which is coarser.
    /// </summary>
    /// <remarks>
    /// A tenth of an inch is about two and a half millimetres, so the bracketed figure is the rougher
    /// of the two. That is the About tab's long-standing choice and the mapping tab now matches it;
    /// worth knowing before anyone reads the inch value as the precise one.
    /// </remarks>
    [Fact]
    public void TheInchFigureIsTheRougherOfTheTwo()
    {
        Assert.Equal(L("100.1 mm  (3.9 in)"), Plain(TabletAboutInfo.FormatLength(100.14)));
        Assert.Equal(L("100.2 mm  (3.9 in)"), Plain(TabletAboutInfo.FormatLength(100.16)));
    }
}
