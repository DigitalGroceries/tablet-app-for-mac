using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace OpenTabletArtist.Controls;

/// <summary>
/// V36 item 22 (Digital Groceries 21 Dec 2026, the Touch tab from the owner's own picture: "Touch area: drag the green corners to limit touch to
/// part of the surface"): the tablet's touch surface, sunken, with the touch area as a green frame and four green corner handles. Drag a corner to
/// resize the area. <see cref="Area"/> is in fractions of the surface (0-1), two-way bindable.
/// </summary>
public class TouchAreaEditor : Control
{
    public static readonly StyledProperty<Rect> AreaProperty =
        AvaloniaProperty.Register<TouchAreaEditor, Rect>(nameof(Area), new Rect(0, 0, 1, 1), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Width / height of the touch surface (the drawing keeps this shape).</summary>
    public static readonly StyledProperty<double> AspectProperty =
        AvaloniaProperty.Register<TouchAreaEditor, double>(nameof(Aspect), 1.6);

    /// <summary>Live finger positions (fractions 0-1 of the surface), drawn as green dots while the fingers touch.</summary>
    public static readonly StyledProperty<System.Collections.Generic.IReadOnlyList<Point>?> TouchesProperty =
        AvaloniaProperty.Register<TouchAreaEditor, System.Collections.Generic.IReadOnlyList<Point>?>(nameof(Touches));
    /// <summary>What the fingers are doing ("2 fingers: scrolling"), written in the middle of the surface.</summary>
    public static readonly StyledProperty<string?> StatusProperty = AvaloniaProperty.Register<TouchAreaEditor, string?>(nameof(Status));

    public System.Collections.Generic.IReadOnlyList<Point>? Touches { get => GetValue(TouchesProperty); set => SetValue(TouchesProperty, value); }
    public string? Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public Rect Area { get => GetValue(AreaProperty); set => SetValue(AreaProperty, value); }
    public double Aspect { get => GetValue(AspectProperty); set => SetValue(AspectProperty, value); }

    const double Handle = 12, MinSize = 0.1;
    int _dragging = -1;   // corner 0 TL, 1 TR, 2 BR, 3 BL

    static TouchAreaEditor() => AffectsRender<TouchAreaEditor>(AreaProperty, AspectProperty, TouchesProperty, StatusProperty);

    public TouchAreaEditor() { Cursor = new Cursor(StandardCursorType.Hand); ClipToBounds = false; }

    /// <summary>The surface drawn inside the control, keeping <see cref="Aspect"/>, centred.</summary>
    /// <summary>The tablet's body: a raised slab with the ExpressKeys and Touch Ring on its left, around the touch surface (owner's picture).</summary>
    internal Rect Body() => new Rect(Bounds.Size).Deflate(4);

    internal Rect Surface()
    {
        var body = Body();
        var b = new Rect(body.X + body.Width * 0.17, body.Y + 22, body.Width * 0.83 - 22, body.Height - 44);
        if (b.Width <= 0 || b.Height <= 0) return b;
        double w = b.Width, h = w / Math.Max(0.1, Aspect);
        if (h > b.Height) { h = b.Height; w = h * Aspect; }
        return new Rect(b.X + (b.Width - w) / 2, b.Y + (b.Height - h) / 2, w, h);
    }

    internal Point Corner(int i)
    {
        var s = Surface(); var a = Area;
        double x = i is 0 or 3 ? a.X : a.Right, y = i is 0 or 1 ? a.Y : a.Bottom;
        return new Point(s.X + x * s.Width, s.Y + y * s.Height);
    }

    static IBrush TopLeftLit() => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.FromRgb(0x8A, 0x8A, 0x8A), 0), new GradientStop(Color.FromRgb(0x8A, 0x8A, 0x8A), 0.5), new GradientStop(Color.FromRgb(0x1E, 0x1E, 0x1E), 0.5), new GradientStop(Color.FromRgb(0x1E, 0x1E, 0x1E), 1) },
    };

    public override void Render(DrawingContext ctx)
    {
        var s = Surface();
        if (s.Width <= 0) return;
        // the tablet body: raised, lit from the top left
        var body = Body();
        ctx.DrawRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromRgb(0x5C, 0x5C, 0x5C), 0), new GradientStop(Color.FromRgb(0x3A, 0x3A, 0x3A), 1) },
        }, new Pen(TopLeftLit(), 1.5), body, 18, 18);
        // the ExpressKeys and the Touch Ring on the left strip (two keys, the ring, two keys)
        double kx = body.X + body.Width * 0.045, kw = body.Width * 0.075, kh = Math.Max(12, body.Height * 0.07);
        double mid = body.Y + body.Height / 2, ringR = Math.Min(kw * 0.62, body.Height * 0.08);
        foreach (var ky in new[] { mid - ringR - kh * 2.6, mid - ringR - kh * 1.4, mid + ringR + kh * 0.4, mid + ringR + kh * 1.6 })
            ctx.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2A)), new Pen(TopLeftLit(), 1), new Rect(kx, ky, kw, kh), 4, 4);
        ctx.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2A)), new Pen(TopLeftLit(), 2), new Point(kx + kw / 2, mid), ringR, ringR);
        ctx.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44)), null, new Point(kx + kw / 2, mid), ringR * 0.45, ringR * 0.45);
        // sunken surface: dark fill, dark top/left edge, light bottom/right lip (light from the top left)
        ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(0x16, 0x16, 0x16)), s, 6);
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x08, 0x08, 0x08)), 1), s.TopLeft, s.TopRight);
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x08, 0x08, 0x08)), 1), s.TopLeft, s.BottomLeft);
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x4A)), 1), s.BottomLeft, s.BottomRight);
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x4A)), 1), s.TopRight, s.BottomRight);
        var green = Color.FromRgb(0x3C, 0xD8, 0x6A);
        var area = new Rect(Corner(0), Corner(2));
        ctx.FillRectangle(new SolidColorBrush(green, 0.10), area);
        ctx.DrawRectangle(new Pen(new SolidColorBrush(green), 1.5), area);
        // live fingers: green rings, and what they are doing in the middle
        if (Touches is { } t)
            foreach (var f in t)
            {
                var fp = new Point(s.X + f.X * s.Width, s.Y + f.Y * s.Height);
                ctx.DrawEllipse(new SolidColorBrush(green, 0.35), new Pen(new SolidColorBrush(Color.FromRgb(0x9C, 0xF4, 0xB4)), 2), fp, 13, 13);
            }
        if (!string.IsNullOrEmpty(Status))
        {
            var ft = new FormattedText(Status, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), 16, new SolidColorBrush(Color.FromRgb(0x8C, 0xF0, 0xA8)));
            ctx.DrawText(ft, new Point(s.X + (s.Width - ft.Width) / 2, s.Y + s.Height * 0.62));
        }
        for (int i = 0; i < 4; i++)
        {
            var c = Corner(i);
            var r = new Rect(c.X - Handle / 2, c.Y - Handle / 2, Handle, Handle);
            ctx.FillRectangle(new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromRgb(0x8C, 0xF0, 0xA8), 0), new GradientStop(green, 0.5), new GradientStop(Color.FromRgb(0x1C, 0x8A, 0x3E), 1) },
            }, r, 2);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        for (int i = 0; i < 4; i++)
            if (Math.Abs(p.X - Corner(i).X) <= Handle && Math.Abs(p.Y - Corner(i).Y) <= Handle) { _dragging = i; e.Pointer.Capture(this); e.Handled = true; return; }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging < 0) return;
        var s = Surface();
        if (s.Width <= 0) return;
        var p = e.GetPosition(this);
        double fx = Math.Clamp((p.X - s.X) / s.Width, 0, 1), fy = Math.Clamp((p.Y - s.Y) / s.Height, 0, 1);
        double l = Area.X, t = Area.Y, r = Area.Right, b = Area.Bottom;
        if (_dragging is 0 or 3) l = Math.Min(fx, r - MinSize); else r = Math.Max(fx, l + MinSize);
        if (_dragging is 0 or 1) t = Math.Min(fy, b - MinSize); else b = Math.Max(fy, t + MinSize);
        Area = new Rect(Math.Round(l, 3), Math.Round(t, 3), Math.Round(r - l, 3), Math.Round(b - t, 3));
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging >= 0) { _dragging = -1; e.Pointer.Capture(null); e.Handled = true; }
    }

    protected override Size MeasureOverride(Size availableSize) => new(Math.Min(availableSize.Width, 620), 380);
}
