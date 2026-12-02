using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OpenTabletArtist.Controls;

/// <summary>
/// V33 #273 (Digital Groceries, 2 Dec 2026: "if the tablet has touch strips ... the app has to show touch strips in the GUI"): an
/// original drawing of a Touch Strip, shown where a ring tablet shows its ring. Up to Version 32 a strip tablet showed no picture at all.
/// Redrawn the same day after the owner's Cintiq 21UX photo ("Make it more square. Remove that zebra strip in the middle. Make it more
/// realistic with depth, shadow and highlight", then "something popping out and not sunken down. Fix it."), meaning by meaning: a slim
/// slot SUNK into the bezel, about 1 wide to 6 tall, with small rounded corners and a flat floor with no marks. Light from the top left,
/// as the ring picture (RingPicture3D): the top and left inner walls are in shadow, the bottom and right inner walls catch the light, and
/// the bezel's lip along the bottom edge shines. App colours (PenDiagramFillBrush); nothing brighter than #E4E4E4 (R12).
/// </summary>
public class StripPicture : Control
{
    public override void Render(DrawingContext context)
    {
        double h = Bounds.Height;
        double w = Math.Min(Bounds.Width, Math.Min(32, h / 5.2));   // the real strip: about 1 wide to 6 tall
        if (w <= 0 || h <= 0) return;
        Color baseC = this.TryFindResource("PenDiagramFillBrush", ActualThemeVariant, out var v) && v is ISolidColorBrush sb
            ? sb.Color : Color.FromRgb(0x4A, 0x4A, 0x4A);
        double x = (Bounds.Width - w) / 2;
        double r = w * 0.18;                                      // nearly square corners, like the real strip
        var slot = new Rect(x, 3, w, h - 6);

        // the bezel lip: lit just below and right of the slot (light from the top left), darker just above and left of it
        context.DrawRectangle(null, new Pen(new SolidColorBrush(Shade(baseC, 70)), 1.2), slot.Translate(new Vector(0.6, 1.2)).Inflate(0.8), r + 1, r + 1);
        context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)), 1.2), slot.Translate(new Vector(-0.6, -1.0)).Inflate(0.8), r + 1, r + 1);

        // the floor: a little darker than the bezel, flat
        context.DrawRectangle(new SolidColorBrush(Shade(baseC, -14)), new Pen(new SolidColorBrush(Shade(baseC, -40)), 1), slot, r, r);

        using (context.PushClip(new RoundedRect(slot, r)))
        {
            // the top inner wall in shadow, fading down the slot; the bottom inner wall lit
            var topWall = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x90, 0, 0, 0), 0), new GradientStop(Color.FromArgb(0x30, 0, 0, 0), 0.06),
                    new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.16), new GradientStop(Color.FromArgb(0x00, 0xE4, 0xE4, 0xE4), 0.90),
                    new GradientStop(Color.FromArgb(0x22, 0xE4, 0xE4, 0xE4), 0.97), new GradientStop(Color.FromArgb(0x40, 0xE4, 0xE4, 0xE4), 1),
                },
            };
            context.DrawRectangle(topWall, null, slot);
            // the left inner wall in shadow, the right one a little lit
            var sideWalls = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x70, 0, 0, 0), 0), new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.30),
                    new GradientStop(Color.FromArgb(0x00, 0xE4, 0xE4, 0xE4), 0.80), new GradientStop(Color.FromArgb(0x26, 0xE4, 0xE4, 0xE4), 1),
                },
            };
            context.DrawRectangle(sideWalls, null, slot);
        }

        // where the light catches the bottom inner edge
        var bottom = new Rect(slot.Left + r * 0.7, slot.Bottom - 2.6, slot.Width - r * 1.4, 1.6);
        context.DrawRectangle(new SolidColorBrush(Shade(baseC, 90)), null, bottom, 0.8, 0.8);
    }

    private static Color Shade(Color c, int d) =>
        Color.FromRgb((byte)Math.Clamp(c.R + d, 0, 0xE4), (byte)Math.Clamp(c.G + d, 0, 0xE4), (byte)Math.Clamp(c.B + d, 0, 0xE4));
}
