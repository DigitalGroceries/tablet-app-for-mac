using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OpenTabletArtist.Controls;

/// <summary>
/// V33 #267 (Digital Groceries, 2 Dec 2026: "change the GUI to show rocker dial instead of touch ring if the tablet has rocker dials";
/// the owner's picture of a ridged dial, 9-dial-look.png in the team's picture folder): an original drawing of a dial - a round body
/// with fine ridges all round its rim and a flat face, no centre button (the 2025 Intuos Pro's dials can't be pressed). Drawn from
/// simple shapes in the app's own colours, never Wacom artwork. The colours follow the ring picture's (PenDiagramFillBrush,
/// TextMutedBrush), so it sits in every look like the Touch Ring does.
/// </summary>
public class DialPicture : Control
{
    /// <summary>Ridges round the rim (the drawing only; the dial itself reports its own clicks).</summary>
    public const int Ridges = 48;

    public override void Render(DrawingContext context)
    {
        double size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0) return;
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
        double r = size / 2;
        IBrush body = Brush("PenDiagramFillBrush", Brushes.DimGray);
        IBrush edge = Brush("TextMutedBrush", Brushes.Gray);

        // the body, with a soft dark rim
        context.DrawEllipse(body, new Pen(edge, 1.5), c, r - 1, r - 1);
        // the ridges: short spokes on the rim, alternately light and dark, like a knurled dial
        var light = new Pen(edge, 2.2, lineCap: PenLineCap.Round);
        var dark = new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), 1.6, lineCap: PenLineCap.Round);
        using (context.PushOpacity(0.75))
            for (int i = 0; i < Ridges; i++)
            {
                double a = i * 2 * Math.PI / Ridges;
                double sx = Math.Sin(a), cy = -Math.Cos(a);
                var from = new Point(c.X + sx * r * 0.80, c.Y + cy * r * 0.80);
                var to = new Point(c.X + sx * r * 0.95, c.Y + cy * r * 0.95);
                context.DrawLine(light, from, to);
                double b = a + Math.PI / Ridges;
                context.DrawLine(dark, new Point(c.X + Math.Sin(b) * r * 0.80, c.Y - Math.Cos(b) * r * 0.80),
                                       new Point(c.X + Math.Sin(b) * r * 0.95, c.Y - Math.Cos(b) * r * 0.95));
            }
        // the flat face inside the ridges, a little lighter at the top so it reads as raised
        var face = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(0x30, 0xE4, 0xE4, 0xE4), 0), new GradientStop(Color.FromArgb(0x30, 0, 0, 0), 1) },
        };
        context.DrawEllipse(body, null, c, r * 0.76, r * 0.76);
        context.DrawEllipse(face, new Pen(edge, 1), c, r * 0.76, r * 0.76);
    }

    private IBrush Brush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : fallback;
}
