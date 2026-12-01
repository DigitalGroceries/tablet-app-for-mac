using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V32 (Digital Groceries, 1 Dec 2026: "See how this overlay card is very hard to read from the text underneath?"): a hint
/// is a card that stands off the page - clearly different from the panel behind it, readable, with a visible edge - at every
/// Lightness step.</summary>
public class HintCardTests
{
    [Fact]
    public void A_hint_stands_off_the_page_and_reads_well_at_every_step()
    {
        for (int step = 0; step < LightnessService.Steps; step++)
        {
            var p = LightnessService.For(step);
            var fill = LightnessService.TipFill(p);
            Assert.True(LightnessService.Contrast(LightnessService.TipText(p), fill) >= 4.5, $"step {step}: hint text");
            Assert.True(LightnessService.Contrast(fill, p.Pane) >= 3.0, $"step {step}: hint card vs page {fill} on {p.Pane}");
            Assert.True(LightnessService.Contrast(LightnessService.TipEdge(p), fill) >= 1.5, $"step {step}: hint edge");
        }
    }
}
