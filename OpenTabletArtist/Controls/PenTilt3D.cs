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
    /// <summary>False draws the pen alone (no tablet slab, direction gauge or tilt arc): used for the owner's step-by-step preview pictures.</summary>
    public static readonly StyledProperty<bool> ShowSurfaceProperty = AvaloniaProperty.Register<PenTilt3D, bool>(nameof(ShowSurface), true);
    public bool ShowSurface { get => GetValue(ShowSurfaceProperty); set => SetValue(ShowSurfaceProperty, value); }

    public double Azimuth { get => GetValue(AzimuthProperty); set => SetValue(AzimuthProperty, value); }
    public double Altitude { get => GetValue(AltitudeProperty); set => SetValue(AltitudeProperty, value); }
    public double? Rotation { get => GetValue(RotationProperty); set => SetValue(RotationProperty, value); }
    public bool HasTilt { get => GetValue(HasTiltProperty); set => SetValue(HasTiltProperty, value); }

    static PenTilt3D() => AffectsRender<PenTilt3D>(AzimuthProperty, AltitudeProperty, RotationProperty, HasTiltProperty, ShowSurfaceProperty, ShowPenProperty);

    // V36 item 24, drawn to match the owner's own pen and tablet in his mockup v2 (Digital Groceries 23 Dec 2026: "Make the same pen as mine and
    // then make the same tablet as mine"): a flat plane, a slab wider at the front than at the back, a dashed drawing area, a lit front edge.
    const double Squash = 0.22;   // how flat the tablet plane looks (seen from the front, above)
    static readonly Color Blue = Color.FromRgb(0x5D, 0x6B, 0xF0), Grey = Color.FromRgb(0xB4, 0xB4, 0xB4),
        Orange = Color.FromRgb(0xE8, 0xA0, 0x30), Pink = Color.FromRgb(0xC7, 0x4B, 0xAE), Light = Color.FromRgb(0xE4, 0xE4, 0xE4);   // the app's brightest (GUI style guide: nothing brighter than #E4E4E4)
    /// <summary>False draws the tablet alone (no pen, no tilt arc): used for the owner's step-by-step preview pictures.</summary>
    public static readonly StyledProperty<bool> ShowPenProperty = AvaloniaProperty.Register<PenTilt3D, bool>(nameof(ShowPen), true);
    public bool ShowPen { get => GetValue(ShowPenProperty); set => SetValue(ShowPenProperty, value); }

    // the slab, in units of the gauge radius R: back corners (±BackX, -BackY), front corners (±FrontX, +FrontY)
    const double TopLineGap = 12;   // + the 8 px row above = one 20 px text line under the heading
    const double BackX = 1.38, BackY = 1.6, FrontX = 1.7, FrontY = 1.8, PenLen = 1.6;

    // V36 item 24, the owner's mockup v2 (23 Dec 2026): the drawing fills its middle column (its height comes from the row it is in, so its
    // bottom lines up with the settings column and the note) and never runs wider than the column.
    protected override Size MeasureOverride(Size availableSize) => new(double.IsInfinity(availableSize.Width) ? 440 : availableSize.Width, 380);   // V36 item 48 (the owner's picture 23 Dec 20:15): taller, so the sliders sit in the lower half

    // a point in 3D (x right, y toward the viewer, z up) on screen
    Point P(double cx, double cy, double x, double y, double z) => new(cx + x, cy + y * Squash - z);

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        // the slab is 2 x FrontX R wide at the front: keep it inside the column, and its bottom edge on the column's bottom
        double R = Math.Max(40, Math.Min(Math.Min(w / 2.0 / FrontX - 2, 170), (h - 24) / (FrontY * Squash + 0.09 + (ShowPen ? PenLen * 0.95 + 0.1 : BackY * Squash + 0.25))));
        // the owner's picture 23 Dec 20:15: the tablet about three quarters of the column wide, with a gap above the note under it
        if (ShowSurface && ShowPen) R = Math.Max(40, Math.Min(R, w * 0.39 / FrontX));
        double Edge = Math.Max(8, R * (ShowSurface && ShowPen ? 0.12 : 0.09));   // the slab's front edge (its thickness)
        double SlabGap = ShowSurface && ShowPen ? 33 : 0;
        double cx = w / 2, cy = h - 2 - Edge - R * FrontY * Squash - SlabGap;
        if (!ShowPen) cy = h / 2 + R * (FrontY - BackY) * Squash / 2 - Edge / 2;
        if (!ShowSurface) R = Math.Min(h * 0.75, w * 0.8) / PenLen;   // the pen alone fills the picture
        double az = (HasTilt ? Azimuth : 0) * Math.PI / 180, alt = (HasTilt ? Altitude : 90) * Math.PI / 180;

        if (ShowSurface)
        {
        // the tablet slab: a dark plate, wider at the front, with a lit front edge (light from the top left). The owner, 23 Dec 2026: "The darkest
        // part of the tablet needs to be brighter than the background. Make the whole tablet 10% brighter." Every slab colour is +10% (+26 levels),
        // so its darkest part (#3E3E3E) is brighter than the page (#2A2A2A).
        Point BL = P(cx, cy, -R * BackX, -R * BackY, 0), BR = P(cx, cy, R * BackX, -R * BackY, 0), FR = P(cx, cy, R * FrontX, R * FrontY, 0), FL = P(cx, cy, -R * FrontX, R * FrontY, 0);
        var edge = new StreamGeometry();
        using (var g = edge.Open())
        {
            g.BeginFigure(FL, true); g.LineTo(FR); g.LineTo(new Point(FR.X, FR.Y + Edge)); g.LineTo(new Point(FL.X, FL.Y + Edge)); g.EndFigure(true);
        }
        ctx.DrawGeometry(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromRgb(0x93, 0x93, 0x93), 0), new GradientStop(Color.FromRgb(0x6C, 0x6C, 0x6C), 0.35), new GradientStop(Color.FromRgb(0x2C, 0x2C, 0x2C), 1) },   // V36 item 48 (the owner's picture 23 Dec 20:15): a darker front edge
        }, null, edge);
        var slab = new StreamGeometry();
        using (var g = slab.Open()) { g.BeginFigure(BL, true); g.LineTo(BR); g.LineTo(FR); g.LineTo(FL); g.EndFigure(true); }
        ctx.DrawGeometry(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromRgb(0x54, 0x54, 0x54), 0), new GradientStop(Color.FromRgb(0x42, 0x42, 0x42), 1) },
        }, new Pen(TopLeftBrush(Color.FromRgb(0x90, 0x90, 0x90), Color.FromRgb(0x3E, 0x3E, 0x3E)), 1), slab);
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x6A, 0x6A, 0x6A)), 1), FL, FR);   // the lit top of the front edge
        // the drawing area: a thin dashed rectangle inside the slab
        var dash = new Pen(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)), 1) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) };
        Point dBL = P(cx, cy, -R * (BackX - 0.17), -R * (BackY - 0.25), 0), dBR = P(cx, cy, R * (BackX - 0.17), -R * (BackY - 0.25), 0),
              dFR = P(cx, cy, R * (FrontX - 0.2), R * (FrontY - 0.25), 0), dFL = P(cx, cy, -R * (FrontX - 0.2), R * (FrontY - 0.25), 0);
        var area = new StreamGeometry();
        using (var g = area.Open()) { g.BeginFigure(dBL, false); g.LineTo(dBR); g.LineTo(dFR); g.LineTo(dFL); g.EndFigure(true); }
        ctx.DrawGeometry(null, dash, area);

        // direction gauge: grey ring with ticks, blue arc from 0 round to the pen's direction, blue pointer line and dot
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(Grey), 2), new Point(cx, cy), R, R * Squash);
        var tick = new Pen(new SolidColorBrush(Grey), 1.5);
        for (int k = 0; k < 8; k++) { double a = k * Math.PI / 4; ctx.DrawLine(tick, P(cx, cy, R * Math.Cos(a), R * Math.Sin(a), 0), P(cx, cy, R * 0.92 * Math.Cos(a), R * 0.92 * Math.Sin(a), 0)); }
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
        // the owner's mockup v2: a blue pointer line from the centre to the dot shows which way the pen points
        if (HasTilt) ctx.DrawLine(new Pen(new SolidColorBrush(Blue), 2.5), new Point(cx, cy), P(cx, cy, R * Math.Cos(az), R * Math.Sin(az), 0));
        if (HasTilt) Dot(ctx, P(cx, cy, R * Math.Cos(az), R * Math.Sin(az), 0), Blue, 1);
        var label = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8));
        void Text(string s, Point at, double size = 11, bool bold = false)
        {
            var ft = new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal), size, bold ? new SolidColorBrush(Light) : label);
            ctx.DrawText(ft, new Point(at.X - ft.Width / 2, at.Y - ft.Height / 2));
        }
        Text("0°", P(cx, cy, R + 14, 0, 0)); Text("180°", P(cx, cy, -R - 20, 0, 0)); Text("270°", P(cx, cy, 0, -R, 10));
        Text("90°", P(cx, cy, 0, R, -9), 13, true);
        }

        if (!ShowPen) return;

        // the pen: tip at the centre, top along (cos alt cos az, cos alt sin az, sin alt)
        double L = R * PenLen;   // the pen's length
        // V36 item 48 T5 (the owner's test 23 Dec 2026: "Make the pen as tall as the space above it allows when the pen is at its highest straight
        // position with at least 1 font line of space left"): upright, the pen's top sits one text line (the heading is 8 px above this control)
        // below the top; never shorter than before.
        if (ShowSurface) L = Math.Max(L, cy - TopLineGap);
        var axis = (X: Math.Cos(alt) * Math.Cos(az), Y: Math.Cos(alt) * Math.Sin(az), Z: Math.Sin(alt));
        if (!ShowSurface) { var mid = P(0, 0, axis.X * L * 0.5, axis.Y * L * 0.5, axis.Z * L * 0.5); cx = w / 2 - mid.X; cy = h / 2 - mid.Y; }   // the pen alone: centred
        Point At(double t) => P(cx, cy, axis.X * L * t, axis.Y * L * t, axis.Z * L * t);
        var tip = At(0); var top = At(1);

        // tilt arc (orange): from the plane under the pen up to the pen, near the tip, with a light orange wedge under it
        if (HasTilt && ShowSurface)
        {
            double r = R * 0.42;
            var arc = new StreamGeometry(); var wedge = new StreamGeometry();
            using (var g = arc.Open())
            using (var f = wedge.Open())
            {
                f.BeginFigure(new Point(cx, cy), true);
                for (int i = 0; i <= 20; i++)
                {
                    double a = alt * i / 20;
                    var p = P(cx, cy, r * Math.Cos(a) * Math.Cos(az), r * Math.Cos(a) * Math.Sin(az), r * Math.Sin(a));
                    if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
                    f.LineTo(p);
                }
                g.EndFigure(false); f.EndFigure(true);
            }
            ctx.DrawGeometry(new SolidColorBrush(Orange, 0.16), null, wedge);
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Orange), 2.5), arc);
        }

        // the rotation ring around the upper barrel, as in the owner's mockup v2: two axes perpendicular to the pen
        var (u, v) = RotationAxes((axis.X, axis.Y, axis.Z));
        double rr = Math.Max(22, L * 0.21); var ringC = (X: axis.X * L * 0.74, Y: axis.Y * L * 0.74, Z: axis.Z * L * 0.74);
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
                    double dt = Math.PI * 2 / 72;   // V36 item 48 T6: each half runs one step past the crossings, so the ring is never broken
                    if (Front(t) == front || Front(t - dt) == front || Front(t + dt) == front) { if (!open) { g.BeginFigure(Ring(t), false); open = true; } else g.LineTo(Ring(t)); }
                    else if (open) { g.EndFigure(false); open = false; }
                }
                if (open) g.EndFigure(false);
            }
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Pink, front ? 1 : 0.85), 3), g0);
        }
        double rot = (Rotation ?? 0) * Math.PI / 180;
        RingHalf(false);
        if (!Front(rot)) Dot(ctx, Ring(rot), Pink, 0.85);   // V36 item 48 T6: the dot always shows (0° for pens without rotation)

        DrawPen(ctx, At, tip, top, Math.Max(5, L * 0.042));

        RingHalf(true);
        if (Front(rot)) Dot(ctx, Ring(rot), Pink, 1);
    }

    /// <summary>The pen body, drawn like the owner's pen in his mockup v2 (23 Dec 2026): one long, slim, neutral grey body with a soft metal sheen
    /// (light from the top left, a bright streak along the lit side), a flat top end, a short cone to the point below a thin collar, and the side
    /// switch as three rounded-rectangle buttons about halfway up the barrel.</summary>
    static void DrawPen(DrawingContext ctx, Func<double, Point> At, Point tip, Point top, double Half)
    {
        var dir = new Vector(top.X - tip.X, top.Y - tip.Y); double len = Math.Max(1e-6, Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y));
        var n = new Vector(-dir.Y / len, dir.X / len);   // across the barrel on screen
        if (n.X + n.Y > 0) n = -n;                        // n points up/left = the lit side
        var along = new Vector(dir.X / len, dir.Y / len);
        Color lit = Color.FromRgb(0xB0, 0xB0, 0xAC), mid = Color.FromRgb(0x80, 0x80, 0x7C), dark = Color.FromRgb(0x46, 0x46, 0x44);
        Point a0 = At(0.11), a1 = top;
        // one outline: the point, a short cone up to full width at 11%, the straight barrel, a flat top end with slightly softened corners
        double k = Half * 0.25;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(tip + n * 0.8, true);
            c.LineTo(At(0.05) + n * Half * 0.55);
            c.QuadraticBezierTo(At(0.09) + n * Half * 0.95, a0 + n * Half);
            c.LineTo(a1 + n * Half - along * k);
            c.QuadraticBezierTo(a1 + n * Half, a1 + n * (Half - k));
            c.LineTo(a1 - n * (Half - k));
            c.QuadraticBezierTo(a1 - n * Half, a1 - n * Half - along * k);
            c.LineTo(a0 - n * Half);
            c.QuadraticBezierTo(At(0.09) - n * Half * 0.95, At(0.05) - n * Half * 0.55);
            c.LineTo(tip - n * 0.8);
            c.EndFigure(true);
        }
        var m = At(0.5);
        ctx.DrawGeometry(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(m + n * Half, RelativeUnit.Absolute), EndPoint = new RelativePoint(m - n * Half, RelativeUnit.Absolute),
            GradientStops = { new GradientStop(mid, 0), new GradientStop(lit, 0.22), new GradientStop(Color.FromRgb(0x96, 0x96, 0x92), 0.4), new GradientStop(mid, 0.65), new GradientStop(dark, 1) },
        }, new Pen(new SolidColorBrush(Color.FromRgb(0x36, 0x36, 0x34)), 1), g);
        // the flat top end: a slightly lighter face
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0xC4, 0xC4, 0xC0)), 1.2), a1 + n * (Half - k) - along * 1, a1 - n * (Half - k) - along * 1);
        // the collar where the cone starts
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x4E)), 1), a0 + n * Half * 0.97, a0 - n * Half * 0.97);
        // the side switch: three rounded-rectangle buttons, raised (light edge on the lit side)
        foreach (double t in new[] { 0.37, 0.435, 0.50 })
        {
            var cpt = At(t) + n * Half * 0.1;
            double ha = Half * 0.7, hc = Half * 0.58, rad = Half * 0.4;   // half length along, half width across, corner
            var o = new StreamGeometry();
            using (var c = o.Open())
            {
                Point Q(double x, double y) => cpt + along * x + n * y;
                c.BeginFigure(Q(-ha + rad, hc), true);
                c.LineTo(Q(ha - rad, hc)); c.QuadraticBezierTo(Q(ha, hc), Q(ha, hc - rad));
                c.LineTo(Q(ha, -hc + rad)); c.QuadraticBezierTo(Q(ha, -hc), Q(ha - rad, -hc));
                c.LineTo(Q(-ha + rad, -hc)); c.QuadraticBezierTo(Q(-ha, -hc), Q(-ha, -hc + rad));
                c.LineTo(Q(-ha, hc - rad)); c.QuadraticBezierTo(Q(-ha, hc), Q(-ha + rad, hc));
                c.EndFigure(true);
            }
            // raised like every button in the app: a soft shadow down-right, a fill lighter at the top left, an edge light top/left and dark bottom/right
            using (ctx.PushTransform(Matrix.CreateTranslation(0.8, 0.8))) ctx.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x2E), 0.7), null, o);
            ctx.DrawGeometry(TopLeftBrush(Color.FromRgb(0x8E, 0x8E, 0x8A), Color.FromRgb(0x62, 0x62, 0x5E)),
                new Pen(TopLeftBrush(Color.FromRgb(0xBC, 0xBC, 0xB8), Color.FromRgb(0x3C, 0x3C, 0x3A)), 1), o);
        }
        // the point
        ctx.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x14)), null, tip, 1.6, 1.6);
    }

    /// <summary>A brush lit from the top left (the app's one light): light at the top-left of whatever it paints, dark at the bottom right.</summary>
    static IBrush TopLeftBrush(Color light, Color dark) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(light, 0), new GradientStop(dark, 1) },
    };

    /// <summary>A marker dot (blue direction dot, pink rotation dot) shaded like a small raised bead: lit at the top left, darker at the bottom
    /// right, a soft shadow down-right and a rim no brighter than #E4E4E4.</summary>
    static void Dot(DrawingContext ctx, Point c, Color col, double alpha)
    {
        static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        ctx.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10), 0.45 * alpha), null, new Point(c.X + 1, c.Y + 1.2), 6.2, 6.2);
        ctx.DrawEllipse(new RadialGradientBrush
        {
            GradientOrigin = new RelativePoint(0.3, 0.3, RelativeUnit.Relative), Center = new RelativePoint(0.4, 0.4, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.7, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.7, RelativeUnit.Relative), Opacity = alpha,
            GradientStops = { new GradientStop(Mix(col, Light, 0.45), 0), new GradientStop(col, 0.55), new GradientStop(Mix(col, Colors.Black, 0.35), 1) },
        }, new Pen(TopLeftBrush(Color.FromArgb((byte)(255 * alpha), 0xE4, 0xE4, 0xE4), Color.FromArgb((byte)(255 * alpha), 0x80, 0x80, 0x80)), 1.3), c, 6, 6);
    }

    /// <summary>V36 item 67: the ring's two axes for a pen along <paramref name="axis"/> (x right, y toward the viewer, z up). The first is
    /// where the dot sits at 0°: the side of the barrel facing the top of the tablet (away from the viewer), as Wacom defines rotation; the
    /// second is a quarter turn clockwise seen from above (to the right for an upright pen). Before, the axes followed the way the pen leaned,
    /// so the same rotation showed on a different side each time the lean changed.</summary>
    public static ((double X, double Y, double Z) Zero, (double X, double Y, double Z) Quarter) RotationAxes((double X, double Y, double Z) axis)
    {
        double d = -axis.Y;   // how much of "away from the viewer" (0, -1, 0) lies along the pen
        var n = Normalize((-d * axis.X, -1 - d * axis.Y, -d * axis.Z));
        if (n.Len < 1e-3) n = (1, 0, 0, 1);   // a pen lying flat, pointing away: no "top" side
        var q = Normalize(Cross(axis, (n.X, n.Y, n.Z)));
        return ((n.X, n.Y, n.Z), (q.X, q.Y, q.Z));
    }

    /// <summary>Where the pink dot sits for a rotation, as a direction from the barrel's middle (x right, y toward the viewer, z up).</summary>
    public static (double X, double Y, double Z) RotationDotSide(double azimuthDeg, double altitudeDeg, double rotationDeg)
    {
        double az = azimuthDeg * Math.PI / 180, alt = altitudeDeg * Math.PI / 180, t = rotationDeg * Math.PI / 180;
        var (u, v) = RotationAxes((Math.Cos(alt) * Math.Cos(az), Math.Cos(alt) * Math.Sin(az), Math.Sin(alt)));
        return (Math.Cos(t) * u.X + Math.Sin(t) * v.X, Math.Cos(t) * u.Y + Math.Sin(t) * v.Y, Math.Cos(t) * u.Z + Math.Sin(t) * v.Z);
    }

    static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    static (double X, double Y, double Z, double Len) Normalize((double X, double Y, double Z) a)
    {
        double l = Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z);
        return l < 1e-9 ? (0, 0, 0, 0) : (a.X / l, a.Y / l, a.Z / l, l);
    }
}
