using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using OpenTabletArtist.Controls;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>Version 31 test build 3 (the owner, 30 Nov 2026: can Scribble also test the colour palette and keyboard typing?).</summary>
public class ScribbleKeysAndColourTests
{
    [AvaloniaFact]
    public void The_Keys_line_shows_what_was_pressed()
    {
        var v = new TestView();
        var text = v.FindControl<TextBlock>("KeysText")!;
        Assert.Equal("—", text.Text);
        v.NoteKey(Key.B, KeyModifiers.None);
        v.NoteKey(Key.LeftShift, KeyModifiers.Shift);
        v.NoteKey(Key.OemOpenBrackets, KeyModifiers.Shift);
        Assert.Contains("B", text.Text);
        Assert.EndsWith("[", text.Text);
        Assert.Equal(2, text.Text!.Split("  ").Length);
    }

    [AvaloniaFact]
    public void The_brush_takes_a_palette_colour_and_falls_back_on_nonsense()
    {
        var c = new PenTestCanvas();
        Assert.Null(c.InkHex);
        c.InkHex = "#E86A1C";
        Assert.Equal("#E86A1C", c.InkHex);
        c.InkHex = "orange-ish";
        Assert.Null(c.InkHex);
    }
}
