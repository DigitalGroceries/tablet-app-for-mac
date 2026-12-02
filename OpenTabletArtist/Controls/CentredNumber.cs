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

    /// <summary>Where the text is drawn so its ink is centred in <paramref name="size"/>, or null when there is nothing to draw.</summary>
    public Point? Origin(Size size)
    {
        var ft = Formatted();
        if (ft == null) return null;
        var ink = ft.BuildGeometry(default)?.Bounds ?? new Rect(0, 0, ft.Width, ft.Height);
        if (ink.Width <= 0 || ink.Height <= 0) ink = new Rect(0, 0, ft.Width, ft.Height);
        return new Point(size.Width / 2 - (ink.X + ink.Width / 2), size.Height / 2 - (ink.Y + ink.Height / 2));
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
