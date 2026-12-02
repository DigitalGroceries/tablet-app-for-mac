using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace OpenTabletArtist.Controls;

/// <summary>
/// V33 #271 (Digital Groceries, 2 Dec 2026: "All toggle numbers are off centre from their circles. Make them centred."): a short
/// text (a mode number) drawn so that the INK of its characters sits in the middle of the control. A TextBlock centres its line
/// box, which holds room above and below the digits, so the digits ended up about 2 px low in the 26 px badges and a "1" a pixel
/// to the left. Font, size, weight and colour are inherited like a TextBlock's (TextElement.*), so the badge styles still apply.
/// </summary>
public class CentredNumber : Control
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<CentredNumber, string?>(nameof(Text));
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<CentredNumber>();
    public static readonly StyledProperty<double> FontSizeProperty = TextElement.FontSizeProperty.AddOwner<CentredNumber>();
    public static readonly StyledProperty<FontWeight> FontWeightProperty = TextElement.FontWeightProperty.AddOwner<CentredNumber>();
    public static readonly StyledProperty<FontFamily> FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner<CentredNumber>();

    static CentredNumber()
    {
        AffectsRender<CentredNumber>(TextProperty, ForegroundProperty, FontSizeProperty, FontWeightProperty, FontFamilyProperty);
        AffectsMeasure<CentredNumber>(TextProperty, FontSizeProperty, FontWeightProperty, FontFamilyProperty);
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }

    private FormattedText? Formatted() => string.IsNullOrEmpty(Text) ? null :
        new FormattedText(Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily, FontStyle.Normal, FontWeight), FontSize, Foreground ?? Brushes.Black);

    private (string? text, double size, FontWeight weight, FontFamily? family) _key;
    private double _inkMiddleX;

    /// <summary>Where the text is drawn so its ink is centred in <paramref name="size"/>, or null when there is nothing to draw.
    /// Up and down: the middle of the ink's outline. Left and right: the middle of the ink's WEIGHT (Digital Groceries, 2 Dec 2026: "the numbers are
    /// still a bit off centre to the right" - a "1" is mostly its upright stroke, which sat 1.5 px right of the middle when its
    /// outline, thin flag included, was centred).</summary>
    public Point? Origin(Size size)
    {
        var ft = Formatted();
        if (ft == null) return null;
        var geo = ft.BuildGeometry(default);
        var ink = geo?.Bounds ?? new Rect(0, 0, ft.Width, ft.Height);
        if (ink.Width <= 0 || ink.Height <= 0) { ink = new Rect(0, 0, ft.Width, ft.Height); geo = null; }
        var key = (Text, FontSize, FontWeight, (FontFamily?)FontFamily);
        if (key != _key) { _key = key; _inkMiddleX = geo == null ? ink.X + ink.Width / 2 : WeightMiddleX(geo, ink); }
        return new Point(size.Width / 2 - _inkMiddleX, size.Height / 2 - (ink.Y + ink.Height / 2));
    }

    /// <summary>The left-right middle of the filled part of <paramref name="geo"/>, sampled on a quarter-pixel grid.</summary>
    internal static double WeightMiddleX(Geometry geo, Rect ink)
    {
        const double step = 0.25;
        double sum = 0; int n = 0;
        for (double y = ink.Top + step / 2; y < ink.Bottom; y += step)
            for (double x = ink.Left + step / 2; x < ink.Right; x += step)
                if (geo.FillContains(new Point(x, y))) { sum += x; n++; }
        return n == 0 ? ink.X + ink.Width / 2 : sum / n;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var ft = Formatted();
        return ft == null ? default : new Size(ft.Width, ft.Height);
    }

    public override void Render(DrawingContext context)
    {
        if (Formatted() is { } ft && Origin(Bounds.Size) is { } at) context.DrawText(ft, at);
    }
}
