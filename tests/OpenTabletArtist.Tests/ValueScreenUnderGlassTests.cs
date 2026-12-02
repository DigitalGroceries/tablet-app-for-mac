using System.Linq;
using Avalonia.Media;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Digital Groceries, 1 Dec 2026 (Version 31 test build 4: every number box gets the dark LCD look, NO sloped sides;
/// and ~15:45 UTC for Version 32: "The pen 'what it does' boxes (Default (erase), and the boxes under BUTTON 2 and BUTTON 1)
/// should look like the way they look as sunken LCD panels and not with embossed effect. They and all number value windows
/// should look the same as if they are one level down and covered with glass.").
/// The pen boxes and the number boxes share InsetBoxBrush / InsetBoxShadow / LcdTextBrush. On EVERY Lightness step, dark
/// and light: the screen is dark, it has glass over it (lighter at the top, darker below), its words are light and easy to
/// read, and its edges are not a bevel (no light band inside the box - that is what made it look embossed).
/// This test exists because on 1 Dec 2026 Claude changed these boxes to a bevelled look, against the decision above.</summary>
public class ValueScreenUnderGlassTests
{
    static object Res(int step, string key) => LightnessService.SunkenResources(step).First(r => r.Key == key).Value;

    [Fact]
    public void TheValueScreenIsDarkGlassOnEveryStep()
    {
        for (int step = 0; step < LightnessService.Steps; step++)
        {
            var glass = (LinearGradientBrush)Res(step, "InsetBoxBrush");
            var stops = glass.GradientStops.OrderBy(s => s.Offset).ToList();
            Assert.True(glass.StartPoint.Point.X == glass.EndPoint.Point.X, $"step {step}: the glass reflection runs from top to bottom");
            Assert.True(LightnessService.Luminance(stops[0].Color) > LightnessService.Luminance(stops[^1].Color),
                $"step {step}: the glass is lighter at the top (its reflection) than at the bottom");
            var pane = LightnessService.For(step).Pane;
            Assert.All(stops, s => Assert.True(LightnessService.Luminance(s.Color) < 0.08,
                $"step {step}: the value screen must be dark (an LCD under glass), found {s.Color}"));
            // under the glass's reflection the screen lies deeper than the panel round it
            Assert.All(stops.Where(s => s.Offset >= 0.48), s => Assert.True(LightnessService.Luminance(s.Color) < LightnessService.Luminance(pane),
                $"step {step}: below its reflection the screen must be darker than the panel it sits in, found {s.Color} on {pane}"));
            var text = ((ISolidColorBrush)Res(step, "LcdTextBrush")).Color;
            Assert.All(stops, s => Assert.True(LightnessService.Contrast(text, s.Color) >= 7.0,
                $"step {step}: the screen's words must be easy to read on it ({LightnessService.Contrast(text, s.Color):0.0}:1)"));
            // V32 2 Dec 2026: the values themselves are green (LcdGreenTextBrush). At least 5.5:1 on every part of every screen (the worst,
            // the glass's top on step 4, is 5.9:1; the usual reading standard is 4.5:1). A brighter green turns mint-white.
            var green = ((ISolidColorBrush)Res(step, "LcdGreenTextBrush")).Color;
            Assert.All(stops, s => Assert.True(LightnessService.Contrast(green, s.Color) >= 5.5,
                $"step {step}: the green values must be easy to read ({LightnessService.Contrast(green, s.Color):0.0}:1)"));
        }
    }

    [Fact]
    public void TheValueScreenIsOneLevelDownNotEmbossed()
    {
        for (int step = 0; step < LightnessService.Steps; step++)
        {
            var shadows = (BoxShadows)Res(step, "InsetBoxShadow");
            var all = Enumerable.Range(0, shadows.Count).Select(i => shadows[i]).ToList();
            Assert.Contains(all, s => s.IsInset && s.Color.R == 0 && s.OffsetX > 0 && s.OffsetY > 0);   // the shade inside, top and left
            Assert.DoesNotContain(all, s => s.IsInset && s.Color.R > 0x80);                            // no light band inside = no bevel
            Assert.All(all.Where(s => !s.IsInset), s => Assert.True(s.Spread <= 1 && s.Blur == 0 && s.OffsetX >= 0 && s.OffsetY >= 0,
                $"step {step}: outside the screen only a hair of light on the lip below and right"));
        }
    }
}
