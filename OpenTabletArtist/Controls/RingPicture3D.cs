using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OpenTabletArtist.Controls;

/// <summary>
/// V33 #267 (a) (Digital Groceries, 2 Dec 2026: "make the Touch Ring graphic more 3D. It should look somewhat like that. Ignore the side
/// dots." - the owner's picture 1-ring-3d-example.png in the team's picture folder: a dark round ring with a raised rim and a
/// flat middle). What it means (the owner, 2 Dec: "Meaning by meaning"): a bright lip on the raised outer rim; inside it a sunken groove,
/// the track the finger slides in - dark where it drops under the rim, lighter as it rises to the middle, its lower wall lit by light from
/// above; then a thin dark gap and a flat, slightly raised middle disc. An original drawing from simple shapes, never Wacom artwork. The live position (WheelGauge) and the centre button are drawn over it, as before. Its greys come from
/// the ring's own colour (PenDiagramFillBrush), so it follows every look; nothing brighter than #E4E4E4 (R12).
/// </summary>
public class RingPicture3D : Control
{
    public override void Render(DrawingContext context)
    {
        double size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0) return;
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
        double r = size / 2;
        Color baseC = this.TryFindResource("PenDiagramFillBrush", ActualThemeVariant, out var v) && v is ISolidColorBrush b ? b.Color : Color.FromRgb(0x4A, 0x4A, 0x4A);
        double inner = r * 0.445;      // the flat middle disc: 0.445 of the ring, as in the owner's example (measured: 57 of 128 px)

        // 1. the outer rim: a dark body with a bright lip that catches the light (brighter at the top)
        context.DrawEllipse(new SolidColorBrush(Shade(baseC, -0x34)), null, c, r, r);
        var rimLight = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Shade(baseC, +0x26), 0), new GradientStop(Shade(baseC, +0x0C), 0.55), new GradientStop(Shade(baseC, +0x1C), 1) },
        };
        context.DrawEllipse(null, new Pen(rimLight, r * 0.06), c, r * 0.95, r * 0.95);

        // 2. the groove the finger slides in: it drops away dark under the outer rim and rises lighter towards the middle
        double grooveOuter = r * 0.92;
        var groove = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Shade(baseC, +0x06), inner / grooveOuter),
                new GradientStop(Shade(baseC, -0x04), 0.78),
                new GradientStop(Shade(baseC, -0x1A), 1.0),
            },
        };
        context.DrawEllipse(groove, null, c, grooveOuter, grooveOuter);
        // light falls in from above: the groove's far (lower) wall is lit, its near (upper) wall is in shadow
        var wall = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x40, 0, 0, 0), 0), new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.40),
                new GradientStop(Color.FromArgb(0x00, 0xE4, 0xE4, 0xE4), 0.65), new GradientStop(Color.FromArgb(0x30, 0xE4, 0xE4, 0xE4), 1),
            },
        };
        using (context.PushGeometryClip(Ring(c, grooveOuter, inner)))
            context.DrawEllipse(wall, null, c, grooveOuter, grooveOuter);

        // 3. a thin dark gap round the middle disc, and 4. the flat disc itself, slightly raised (a touch lighter at its top)
        context.DrawEllipse(null, new Pen(new SolidColorBrush(Shade(baseC, -0x30)), r * 0.035), c, inner + r * 0.02, inner + r * 0.02);
        var disc = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Shade(baseC, +0x14), 0), new GradientStop(Shade(baseC, +0x08), 0.5), new GradientStop(Shade(baseC, +0x02), 1) },
        };
        context.DrawEllipse(disc, null, c, inner, inner);
    }

    /// <summary>The band between two circles round <paramref name="c"/> (for clipping the groove's walls).</summary>
    private static Geometry Ring(Point c, double outer, double innerR)
    {
        var g = new GeometryGroup { FillRule = FillRule.EvenOdd };
        g.Children.Add(new EllipseGeometry(new Rect(c.X - outer, c.Y - outer, outer * 2, outer * 2)));
        g.Children.Add(new EllipseGeometry(new Rect(c.X - innerR, c.Y - innerR, innerR * 2, innerR * 2)));
        return g;
    }

    private static Color Shade(Color c, int d) =>
        Color.FromRgb((byte)Math.Clamp(c.R + d, 0, 0xE4), (byte)Math.Clamp(c.G + d, 0, 0xE4), (byte)Math.Clamp(c.B + d, 0, 0xE4));
}
