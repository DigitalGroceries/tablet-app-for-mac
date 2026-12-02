using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OpenTabletArtist.Controls;

/// <summary>
/// V33 #273 (Digital Groceries, 2 Dec 2026: "if the tablet has touch strips ... the app has to show touch strips in the GUI"): an
/// original drawing of a Touch Strip - an upright rounded groove with fine ribs - shown where a ring tablet shows its ring. Up to
/// Version 32 a strip tablet showed no picture at all. App colours (PenDiagramFillBrush, TextMutedBrush), never Wacom artwork.
/// </summary>
public class StripPicture : Control
{
    public override void Render(DrawingContext context)
    {
        double w = Math.Min(Bounds.Width, 46), h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        double x = (Bounds.Width - w) / 2;
        IBrush body = this.TryFindResource("PenDiagramFillBrush", ActualThemeVariant, out var b) && b is IBrush bb ? bb : Brushes.DimGray;
        IBrush edge = this.TryFindResource("TextMutedBrush", ActualThemeVariant, out var e) && e is IBrush eb ? eb : Brushes.Gray;
        var outer = new Rect(x, 0, w, h);
        context.DrawRectangle(body, new Pen(edge, 1.5), outer, w / 2, w / 2);
        // the groove the finger slides in
        var groove = outer.Deflate(new Thickness(w * 0.28, w * 0.35));
        context.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), new Pen(edge, 1), groove, groove.Width / 2, groove.Width / 2);
        // fine ribs across the groove
        var rib = new Pen(edge, 1);
        using (context.PushOpacity(0.5))
            for (double y = groove.Top + 10; y < groove.Bottom - 8; y += 8)
                context.DrawLine(rib, new Point(groove.Left + 3, y), new Point(groove.Right - 3, y));
    }
}
