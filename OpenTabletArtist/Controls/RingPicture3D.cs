using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OpenTabletArtist.Controls;

/// <summary>
/// V33 #267 (a) (Digital Groceries, 2 Dec 2026: "make the Touch Ring graphic more 3D. It should look somewhat like that. Ignore the side
/// dots." - the owner's picture 1-ring-3d-example.png in the team's picture folder: a dark round ring with a raised rim and a sunken middle
/// circle). An original drawing from simple shapes, never Wacom artwork: a dark edge, a bowl that is lightest at its rim and darker towards
/// the middle (so the rim reads as raised), and a sunken middle circle - dark outline, dark at its top and lighter at its bottom, as light
/// from above falls into a hollow. The live position (WheelGauge) and the centre button are drawn over it, as before. Its greys come from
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

        // the dark edge round the whole ring
        context.DrawEllipse(new SolidColorBrush(Shade(baseC, -0x30)), null, c, r, r);
        // the bowl: lightest at its rim, darker towards the middle, and a little lighter at the top than at the bottom
        var bowl = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Shade(baseC, -0x14), 0.45),
                new GradientStop(Shade(baseC, +0x06), 0.80),
                new GradientStop(Shade(baseC, +0x1C), 0.96),
                new GradientStop(Shade(baseC, -0x08), 1.0),
            },
        };
        context.DrawEllipse(bowl, null, c, r * 0.94, r * 0.94);
        var topLight = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(0x26, 0xE4, 0xE4, 0xE4), 0), new GradientStop(Color.FromArgb(0x00, 0xE4, 0xE4, 0xE4), 0.5),
                              new GradientStop(Color.FromArgb(0x30, 0, 0, 0), 1) },
        };
        context.DrawEllipse(topLight, new Pen(new SolidColorBrush(Shade(baseC, +0x22)), 1), c, r * 0.94, r * 0.94);

        // the sunken middle circle: a dark outline, dark at its top and lighter at its bottom
        double m = r * 0.52;
        var hollow = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Shade(baseC, -0x1C), 0), new GradientStop(Shade(baseC, +0x10), 1) },
        };
        context.DrawEllipse(hollow, new Pen(new SolidColorBrush(Shade(baseC, -0x34)), 2.5), c, m, m);
        // a thin light lip on the lower edge of the hollow
        var lip = new Pen(new SolidColorBrush(Color.FromArgb(0x50, 0xE4, 0xE4, 0xE4)), 1.2);
        context.DrawGeometry(null, lip, Arc(c, m + 1.6, 30, 150));
    }

    private static Color Shade(Color c, int d) =>
        Color.FromRgb((byte)Math.Clamp(c.R + d, 0, 0xE4), (byte)Math.Clamp(c.G + d, 0, 0xE4), (byte)Math.Clamp(c.B + d, 0, 0xE4));

    /// <summary>An arc of the circle round <paramref name="c"/> from <paramref name="fromDeg"/> to <paramref name="toDeg"/> (0 = 3 o'clock, clockwise).</summary>
    private static Geometry Arc(Point c, double r, double fromDeg, double toDeg)
    {
        Point P(double deg) => new(c.X + r * Math.Cos(deg * Math.PI / 180), c.Y + r * Math.Sin(deg * Math.PI / 180));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(fromDeg), false);
            ctx.ArcTo(P(toDeg), new Size(r, r), 0, toDeg - fromDeg > 180, SweepDirection.Clockwise);
            ctx.EndFigure(false);
        }
        return g;
    }
}
