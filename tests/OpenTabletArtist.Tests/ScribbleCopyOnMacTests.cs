using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Version 31 (TASKS #255, GitHub issue #126): Scribble's Copy did nothing on a Mac, because the clipboard code had
/// a way for Windows and for Linux only. On a Mac the drawing now goes on the clipboard as a PNG picture.</summary>
public class ScribbleCopyOnMacTests
{
    [Fact]
    public void The_drawing_is_encoded_as_a_real_PNG()
    {
        var bgra = new byte[4 * 3 * 2];
        for (int i = 0; i < bgra.Length; i += 4) { bgra[i] = 10; bgra[i + 1] = 20; bgra[i + 2] = 30; bgra[i + 3] = 255; }
        var png = ClipboardImage.EncodePng(bgra, 3, 2);
        Assert.True(png.Length > 8);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        using var back = SkiaSharp.SKBitmap.Decode(png);
        Assert.Equal(3, back.Width); Assert.Equal(2, back.Height);
        var px = back.GetPixel(1, 1);
        Assert.Equal((30, 20, 10), ((int)px.Red, (int)px.Green, (int)px.Blue));
    }

    [Fact]
    public void The_Mac_script_puts_that_file_on_the_clipboard_as_a_PNG_picture()
    {
        string script = ClipboardImage.MacCopyScript("/tmp/a \"b\".png");
        Assert.Equal("set the clipboard to (read (POSIX file \"/tmp/a \\\"b\\\".png\") as «class PNGf»)", script);
    }

    [Fact]
    public void A_picture_with_too_few_bytes_is_refused_on_every_system()
    {
        Assert.False(ClipboardImage.CopyBgra(new byte[4], 3, 2));
        Assert.False(ClipboardImage.CopyBgra(new byte[0], 0, 0));
    }
}
