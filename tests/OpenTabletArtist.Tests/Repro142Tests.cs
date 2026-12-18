using System;
using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

public class Repro142Tests
{
    

    [Fact]
    public void Fuzz_ClampArea_like_a_corner_drag_on_a_PTH651()
    {
        float fullW = 223.52f, fullH = 139.7f;
        var max = AreaMappingCalculator.FitForRotation(fullW, fullH, 3840, 2160, 0);
        float min = Math.Max(2, max.Width * 0.1f);
        var rnd = new Random(142); int fails = 0; string first = "";
        for (int i = 0; i < 200000; i++)
        {
            float w = (float)(rnd.NextDouble() * 400), h = w / (3840f / 2160f);
            float cx = (float)(rnd.NextDouble() * 300 - 40), cy = (float)(rnd.NextDouble() * 200 - 30);
            int rot = 0;
            try { AreaMappingCalculator.ClampArea(w, h, cx, cy, rot, fullW, fullH, min); }
            catch (Exception ex) { if (fails++ == 0) first = $"w={w:R} h={h:R} cx={cx} cy={cy} rot={rot}: {ex.GetType().Name}: {ex.Message}"; }
        }
        Console.WriteLine($"max {max.Width}x{max.Height}; fails {fails}; first: {first}");
        Assert.True(fails == 0, $"max {max.Width}x{max.Height}; fails {fails}; first: {first}");
    }
}
