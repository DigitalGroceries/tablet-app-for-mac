using OpenTabletArtist.Controls;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>The Customise menu's Copy gives both drawings in one picture, raw pressure left and processed pressure right
/// (Digital Groceries 24 Dec 2026, asked which one Copy should take: "Correct. Fix that"; before, it took the left one only).</summary>
public class CopyBothDrawingsTests
{
    static (byte[] Bgra, int Width, int Height) Solid(int w, int h, byte b, byte g, byte r)
    {
        var px = new byte[w * h * 4];
        for (int i = 0; i < px.Length; i += 4) { px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 255; }
        return (px, w, h);
    }

    static (int, int, int) At((byte[] Bgra, int Width, int Height) p, int x, int y)
    {
        int i = (y * p.Width + x) * 4;
        return (p.Bgra[i], p.Bgra[i + 1], p.Bgra[i + 2]);
    }

    [Fact]
    public void Both_drawings_are_side_by_side_with_the_gap_between()
    {
        var raw = Solid(4, 3, 10, 10, 10);
        var processed = Solid(5, 3, 200, 0, 0);
        var both = PenTestCanvas.SideBySide(raw, processed, 2)!.Value;
        Assert.Equal(4 + 2 + 5, both.Width);
        Assert.Equal(3, both.Height);
        Assert.Equal((10, 10, 10), At(both, 0, 0));        // raw on the left
        Assert.Equal((10, 10, 10), At(both, 3, 2));
        Assert.Equal((10, 10, 10), At(both, 4, 1));        // the gap takes the canvas background
        Assert.Equal((200, 0, 0), At(both, 6, 0));         // processed on the right
        Assert.Equal((200, 0, 0), At(both, 10, 2));
    }

    [Fact]
    public void A_shorter_drawing_is_padded_with_the_background()
    {
        var both = PenTestCanvas.SideBySide(Solid(2, 4, 1, 2, 3), Solid(2, 2, 9, 9, 9), 0)!.Value;
        Assert.Equal(4, both.Height);
        Assert.Equal((9, 9, 9), At(both, 3, 1));
        Assert.Equal((1, 2, 3), At(both, 3, 3));
    }

    [Fact]
    public void One_missing_drawing_gives_the_other_alone()
    {
        var only = Solid(3, 3, 5, 5, 5);
        Assert.Equal(3, PenTestCanvas.SideBySide(null, only, 16)!.Value.Width);
        Assert.Equal(3, PenTestCanvas.SideBySide(only, null, 16)!.Value.Width);
        Assert.Null(PenTestCanvas.SideBySide(null, null, 16));
    }

    /// <summary>Grok Bot's review (24 Dec 2026): the snapshots are in screen pixels, so the gap scales with the screen.</summary>
    [Theory]
    [InlineData(1.0, 16)]
    [InlineData(2.0, 32)]
    [InlineData(0.0, 16)]
    public void The_gap_is_as_wide_as_on_screen(double scale, int pixels) =>
        Assert.Equal(pixels, OpenTabletArtist.Views.DynamicsView.GapPixels(scale));
}
