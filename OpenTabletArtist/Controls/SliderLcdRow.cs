using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;

namespace OpenTabletArtist.Controls;

/// <summary>
/// THE slider with its green number box: one control, copied wherever the app needs one, so every copy
/// has the same slider length, gap and number box (the owner, 24 Dec 2026: "You ALWAYS create GUI elements that
/// are the same one by one instead of copying 1 and multiplying it in all the spaces it is found thus
/// insuring that they are all exactly the same."; GUI style guide 1b). Only the values differ. The test
/// SameElementsSameSizeTests checks the copies in a column line up.
/// </summary>
public class SliderLcdRow : Grid
{
    /// <summary>The number box's width and its gap, the same for every copy.</summary>
    public const double BoxWidth = 58, Gap = 6;

    public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<SliderLcdRow, double>(nameof(Minimum), 0);
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<SliderLcdRow, double>(nameof(Maximum), 1);
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<SliderLcdRow, double>(nameof(Value), 0, defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<double> TickFrequencyProperty = AvaloniaProperty.Register<SliderLcdRow, double>(nameof(TickFrequency), 0);
    public static readonly StyledProperty<bool> SnapProperty = AvaloniaProperty.Register<SliderLcdRow, bool>(nameof(Snap));
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<SliderLcdRow, string?>(nameof(Text), defaultBindingMode: BindingMode.TwoWay);

    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double TickFrequency { get => GetValue(TickFrequencyProperty); set => SetValue(TickFrequencyProperty, value); }
    public bool Snap { get => GetValue(SnapProperty); set => SetValue(SnapProperty, value); }
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public Slider Slider { get; }
    public TextBox Box { get; }

    public SliderLcdRow()
    {
        ColumnDefinitions = new ColumnDefinitions($"*,{Gap},{BoxWidth}");
        Slider = new Slider { TickPlacement = TickPlacement.BottomRight, VerticalAlignment = VerticalAlignment.Center };
        Slider.Classes.Add("compact");
        Slider.Bind(RangeBase.MinimumProperty, this.GetObservable(MinimumProperty));
        Slider.Bind(RangeBase.MaximumProperty, this.GetObservable(MaximumProperty));
        Slider.Bind(Slider.TickFrequencyProperty, this.GetObservable(TickFrequencyProperty));
        Slider.Bind(Slider.IsSnapToTickEnabledProperty, this.GetObservable(SnapProperty));
        Slider[!RangeBase.ValueProperty] = this[!ValueProperty];
        Slider.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) Value = Slider.Value; };
        Box = new TextBox { Width = BoxWidth, MinWidth = 0, HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontWeight = Avalonia.Media.FontWeight.SemiBold };
        Box.Classes.Add("lcd");
        Box[!TextBox.TextProperty] = this[!TextProperty];
        Box.LostFocus += (_, _) => Text = Box.Text;
        SetColumn(Box, 2);
        Children.Add(Slider);
        Children.Add(Box);
    }
}
