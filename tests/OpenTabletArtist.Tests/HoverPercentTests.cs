using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Test build 4 (the owner, 1 Dec 2026: "255 what?"): Max hover is shown as 1 to 100 %, not the tablet's raw 1 to 255.</summary>
public class HoverPercentTests
{
    [Theory]
    [InlineData(255, 100)]
    [InlineData(127, 50)]
    [InlineData(128, 50)]
    [InlineData(1, 1)]
    [InlineData(26, 10)]
    public void The_raw_value_is_shown_as_a_percentage(double raw, int percent)
        => Assert.Equal(percent, TabletDetailViewModel.HoverPercent(raw));
}
