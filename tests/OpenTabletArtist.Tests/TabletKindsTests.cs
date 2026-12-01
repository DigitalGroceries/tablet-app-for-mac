using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V32 (Digital Groceries' test, 1 Dec 2026; Daniel, GitHub #126): calibration is for pen displays; tablets without a
/// screen are known by their Wacom model code. Unknown names keep the pen-display behaviour.</summary>
public class TabletKindsTests
{
    [Theory]
    [InlineData("Wacom PTK-440", true)]
    [InlineData("Wacom PTH-860", true)]
    [InlineData("Wacom PTH-660", true)]
    [InlineData("Wacom PTH-651", true)]
    [InlineData("Wacom CTL-472", true)]
    [InlineData("Wacom CTH-460", true)]
    [InlineData("Wacom MTE-450", true)]
    [InlineData("Wacom PTZ-630", true)]
    [InlineData("Wacom Cintiq 16 (DTK-1660)", false)]
    [InlineData("Wacom DTH-2700", false)]
    [InlineData("Wacom Cintiq 18SX (PL-800-U)", false)]
    [InlineData("XP-Pen Artist 12", false)]
    [InlineData("Huion H610 Pro", false)]
    [InlineData("Design Tablet", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Screenless_tablets_are_known_by_their_model_code(string? name, bool screenless) =>
        Assert.Equal(screenless, TabletKinds.IsScreenless(name));
}
