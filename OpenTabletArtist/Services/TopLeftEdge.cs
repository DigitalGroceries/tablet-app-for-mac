using System;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;

namespace OpenTabletArtist.Services;

/// <summary>
/// Item 35 (Digital Groceries 22 Dec 2026, before-and-after picture: "The new buttons look better"; light look and the tab
/// you are on: "The right picture looks so much better"): every raised edge is lit from the top left, like the rest of the
/// app. The top and left edges are light, the bottom and right ones dark, and the change sits exactly on the line from the
/// top-right corner to the bottom-left corner.
///
/// A brush that is only relative to the control can't do that: a relative corner-to-corner gradient changes colour across
/// the top-left to bottom-right diagonal of a square, not of a wide button, so the light ran down into the bottom edge of
/// every wide button. So the theme hands out a <see cref="Template"/> brush (light, dark), and this helper swaps it, on
/// every Border and ContentPresenter that gets one, for a brush made to that control's own size, again whenever it is
/// resized. It uses SetCurrentValue, so a style that later sets another edge (a focus ring, the danger edge) still wins,
/// and the swap runs again when the style goes back to the template.
/// </summary>
public static class TopLeftEdge
{
    /// <summary>The theme's description of one edge: the colour of the lit (top, left) and the shaded (bottom, right) sides.</summary>
    public sealed class Mark { public Color Light; public Color Dark; }

    static readonly ConditionalWeakTable<IBrush, Mark> Templates = new();
    static readonly ConditionalWeakTable<IBrush, object> Made = new();
    static readonly ConditionalWeakTable<Control, Mark> Current = new();
    static bool _hooked;

    /// <summary>A theme brush meaning "a top-left lit edge in these two colours". Drawn as a plain light-to-dark diagonal
    /// where the helper is not hooked (a test that renders a single control without the app).</summary>
    public static IBrush Template(Color light, Color dark)
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(light, 0), new GradientStop(light, 0.5), new GradientStop(dark, 0.5), new GradientStop(dark, 1) },
        };
        Templates.Add(b, new Mark { Light = light, Dark = dark });
        return b;
    }

    public static bool IsTemplate(IBrush? b) => b is not null && Templates.TryGetValue(b, out _);

    /// <summary>The colours of a template brush, or of a brush the helper made from one (for tests).</summary>
    public static Mark? ColoursOf(IBrush? b) => b is not null && Templates.TryGetValue(b, out var m) ? m : null;

    /// <summary>Hook once, at app start. Every Border and ContentPresenter in every window is covered from then on.</summary>
    public static void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        Border.BorderBrushProperty.Changed.AddClassHandler<Border>((c, _) => Refresh(c, c.BorderBrush, b => c.SetCurrentValue(Border.BorderBrushProperty, b)));
        Border.BoundsProperty.Changed.AddClassHandler<Border>((c, _) => Resize(c, b => c.SetCurrentValue(Border.BorderBrushProperty, b)));
        ContentPresenter.BorderBrushProperty.Changed.AddClassHandler<ContentPresenter>((c, _) => Refresh(c, c.BorderBrush, b => c.SetCurrentValue(ContentPresenter.BorderBrushProperty, b)));
        ContentPresenter.BoundsProperty.Changed.AddClassHandler<ContentPresenter>((c, _) => Resize(c, b => c.SetCurrentValue(ContentPresenter.BorderBrushProperty, b)));
    }

    static void Refresh(Control c, IBrush? brush, Action<IBrush> set)
    {
        if (brush is null) { Current.Remove(c); return; }
        if (Made.TryGetValue(brush, out _)) return;              // our own sized brush: nothing to do
        if (!Templates.TryGetValue(brush, out var mark)) { Current.Remove(c); return; }   // another edge (focus ring, danger): leave it
        Current.AddOrUpdate(c, mark);
        Apply(c, mark, set);
    }

    static void Resize(Control c, Action<IBrush> set)
    {
        if (Current.TryGetValue(c, out var mark)) Apply(c, mark, set);
    }

    static void Apply(Control c, Mark mark, Action<IBrush> set)
    {
        var size = c.Bounds.Size;
        if (size.Width < 1 || size.Height < 1) return;            // not laid out yet: Bounds will change and call again
        set(Sized(size.Width, size.Height, mark.Light, mark.Dark));
    }

    /// <summary>The edge for one control of this size: light above and left of the top-right to bottom-left line, dark below
    /// and right of it, with a sharp change at the two corners (a mitre), the way the approved picture was drawn.</summary>
    public static IBrush Sized(double w, double h, Color light, Color dark)
    {
        double len = Math.Sqrt(w * w + h * h), k = 0.4;
        double dx = h / len * k, dy = w / len * k, cx = w / 2, cy = h / 2;
        var g = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(cx - dx, cy - dy, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(cx + dx, cy + dy, RelativeUnit.Absolute),
            GradientStops = { new GradientStop(light, 0), new GradientStop(dark, 1) },
        };
        Made.Add(g, new object());
        Templates.Add(g, new Mark { Light = light, Dark = dark });   // so ColoursOf works on it too
        return g;
    }
}
