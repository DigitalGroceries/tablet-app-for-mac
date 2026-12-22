using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OpenTabletArtist.Controls;

/// <summary>
/// V36 item 24 (Digital Groceries 21 Dec 2026: "Can we do something similar but better"; drawn from the owner's own edited picture): the pen in 3D over
/// a tablet plane, following the real pen. Direction (azimuth) is a gauge on the plane: BLUE from 0° round to the pen's direction (the blue dot), GREY
/// for the rest. Tilt (altitude) is an orange arc between the plane and the pen. Rotation (Art Pen) is a pink ring AROUND the barrel: its back half
/// passes behind the pen, its front half in front; the dot shows where the pen's side buttons face. Light from the top left on the chrome barrel.
/// </summary>
public class PenTilt3D : Control
{
    public static readonly StyledProperty<double> AzimuthProperty = AvaloniaProperty.Register<PenTilt3D, double>(nameof(Azimuth));
    public static readonly StyledProperty<double> AltitudeProperty = AvaloniaProperty.Register<PenTilt3D, double>(nameof(Altitude), 90);
    public static readonly StyledProperty<double?> RotationProperty = AvaloniaProperty.Register<PenTilt3D, double?>(nameof(Rotation));
    public static readonly StyledProperty<bool> HasTiltProperty = AvaloniaProperty.Register<PenTilt3D, bool>(nameof(HasTilt));

    public double Azimuth { get => GetValue(AzimuthProperty); set => SetValue(AzimuthProperty, value); }
    public double Altitude { get => GetValue(AltitudeProperty); set => SetValue(AltitudeProperty, value); }
    public double? Rotation { get => GetValue(RotationProperty); set => SetValue(RotationProperty, value); }
    public bool HasTilt { get => GetValue(HasTiltProperty); set => SetValue(HasTiltProperty, value); }

    static PenTilt3D() => AffectsRender<PenTilt3D>(AzimuthProperty, AltitudeProperty, RotationProperty, HasTiltProperty);

    const double Squash = 0.32;   // how flat the tablet plane looks (seen from the front, above)
    static readonly Color Blue = Color.FromRgb(0x4A, 0x8C, 0xFF), Grey = Color.FromRgb(0x8A, 0x8A, 0x8A),
        Orange = Color.FromRgb(0xF0, 0x9A, 0x30), Pink = Color.FromRgb(0xF0, 0x5A, 0xC8);

    protected override Size MeasureOverride(Size availableSize) => new(Math.Min(availableSize.Width, 440), 330);

    // a point in 3D (x right, y toward the viewer, z up) on screen
    Point P(double cx, double cy, double x, double y, double z) => new(cx + x, cy + y * Squash - z);

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        double cx = w / 2, cy = h * 0.74, R = Math.Min(w * 0.42, 170);
        double az = (HasTilt ? Azimuth : 0) * Math.PI / 180, alt = (HasTilt ? Altitude : 90) * Math.PI / 180;

        // the tablet slab: a dark sunken plate (light from the top left: lighter back/left rim)
        var slab = new StreamGeometry();
        using (var g = slab.Open())
        {
            g.BeginFigure(P(cx, cy, -R * 1.25, -R * 1.05, 0), true);
            g.LineTo(P(cx, cy, R * 1.25, -R * 1.05, 0)); g.LineTo(P(cx, cy, R * 1.45, R * 1.1, 0)); g.LineTo(P(cx, cy, -R * 1.45, R * 1.1, 0));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x24, 0x24, 0x24)), new Pen(new SolidColorBrush(Color.FromRgb(0x5A, 0x5A, 0x5A)), 1), slab);

        // direction gauge: grey ring, blue arc from 0 round to the pen's direction, blue dot
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(Grey), 2), new Point(cx, cy), R, R * Squash);
        if (HasTilt && Azimuth > 0.5)
        {
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(P(cx, cy, R, 0, 0), false);
                int n = Math.Max(2, (int)(Azimuth / 3));
                for (int i = 1; i <= n; i++) { double a = az * i / n; g.LineTo(P(cx, cy, R * Math.Cos(a), R * Math.Sin(a), 0)); }
                g.EndFigure(false);
            }
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Blue), 3), arc);
        }
        if (HasTilt) ctx.DrawEllipse(new SolidColorBrush(Blue), new Pen(new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE4)), 1), P(cx, cy, R * Math.Cos(az), R * Math.Sin(az), 0), 5, 5);
        var label = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8));
        void Text(string s, Point at) { var ft = new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, label); ctx.DrawText(ft, new Point(at.X - ft.Width / 2, at.Y - ft.Height / 2)); }
        Text("0°", P(cx, cy, R + 16, 0, 0)); Text("90°", P(cx, cy, 0, R + 30, 0)); Text("180°", P(cx, cy, -R - 20, 0, 0)); Text("270°", P(cx, cy, 0, -R - 34, 0));

        // the pen: tip at the centre, top along (cos alt cos az, cos alt sin az, sin alt)
        double L = R * 1.15;
        var axis = (X: Math.Cos(alt) * Math.Cos(az), Y: Math.Cos(alt) * Math.Sin(az), Z: Math.Sin(alt));
        Point At(double t) => P(cx, cy, axis.X * L * t, axis.Y * L * t, axis.Z * L * t);
        var tip = At(0); var top = At(1);

        // tilt arc (orange): from the plane under the pen up to the pen, near the tip
        if (HasTilt)
        {
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                double r = 46; bool first = true;
                for (int i = 0; i <= 20; i++)
                {
                    double a = alt * i / 20;
                    var p = P(cx, cy, r * Math.Cos(a) * Math.Cos(az), r * Math.Cos(a) * Math.Sin(az), r * Math.Sin(a));
                    if (first) { g.BeginFigure(p, false); first = false; } else g.LineTo(p);
                }
                g.EndFigure(false);
            }
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Orange), 3), arc);
        }

        // the rotation ring around the barrel at 75% up the pen: two axes perpendicular to the pen
        var u = Normalize(Cross((axis.X, axis.Y, axis.Z), (0, 0, 1))); if (u.Len < 1e-3) u = (1, 0, 0, 1);
        var v = Normalize(Cross((axis.X, axis.Y, axis.Z), (u.X, u.Y, u.Z)));
        double rr = 22; var ringC = (X: axis.X * L * 0.75, Y: axis.Y * L * 0.75, Z: axis.Z * L * 0.75);
        Point Ring(double t) => P(cx, cy, ringC.X + rr * (Math.Cos(t) * u.X + Math.Sin(t) * v.X), ringC.Y + rr * (Math.Cos(t) * u.Y + Math.Sin(t) * v.Y), ringC.Z + rr * (Math.Cos(t) * u.Z + Math.Sin(t) * v.Z));
        // a ring point is "in front" when it is nearer the viewer (larger y) than the barrel's middle there
        bool Front(double t) => (Math.Cos(t) * u.Y + Math.Sin(t) * v.Y) > 0;
        void RingHalf(bool front)
        {
            var g0 = new StreamGeometry(); bool open = false;
            using (var g = g0.Open())
            {
                for (int i = 0; i <= 72; i++)
                {
                    double t = i * Math.PI * 2 / 72;
                    if (Front(t) == front) { if (!open) { g.BeginFigure(Ring(t), false); open = true; } else g.LineTo(Ring(t)); }
                    else if (open) { g.EndFigure(false); open = false; }
                }
                if (open) g.EndFigure(false);
            }
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Pink, front ? 1 : 0.55), front ? 3 : 2.5), g0);
        }
        double rot = (Rotation ?? 0) * Math.PI / 180;
        RingHalf(false);
        if (!Front(rot) && Rotation != null) ctx.DrawEllipse(new SolidColorBrush(Pink, 0.6), null, Ring(rot), 4.5, 4.5);

        // barrel: chrome, lit from the top left; then the nib
        var barrelPen = new Pen(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromRgb(0xE4, 0xE4, 0xE4), 0), new GradientStop(Color.FromRgb(0x9A, 0x9A, 0x9A), 0.5), new GradientStop(Color.FromRgb(0x50, 0x50, 0x50), 1) },
        }, 16, lineCap: PenLineCap.Round);
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2A)), 18, lineCap: PenLineCap.Round), At(0.12), top);
        ctx.DrawLine(barrelPen, At(0.12), top);
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C)), 7, lineCap: PenLineCap.Round), tip, At(0.13));
        ctx.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10)), null, tip, 2.5, 2.5);

        RingHalf(true);
        if (Front(rot) && Rotation != null) ctx.DrawEllipse(new SolidColorBrush(Pink), new Pen(new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE4)), 1), Ring(rot), 5, 5);
    }

    static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    static (double X, double Y, double Z, double Len) Normalize((double X, double Y, double Z) a)
    {
        double l = Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z);
        return l < 1e-9 ? (0, 0, 0, 0) : (a.X / l, a.Y / l, a.Z / l, l);
    }
}
