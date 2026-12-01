using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Controls;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>Version 31 (Digital Groceries, 1 Dec 2026): every number box looks like the Pen page's dark value boxes - flat and
/// dark with a soft shade inside and a fine light edge, like a small LCD screen - and keeps its round corners.</summary>
public class NumberBoxLookTests
{
    [AvaloniaFact]
    public void A_sliders_number_box_is_an_LCD_box_with_round_corners()
    {
        var slider = new LabeledSlider { Label = "Speed", Minimum = 0, Maximum = 100, Value = 50, ShowValue = true };
        var w = new Window { Width = 500, Height = 120, Content = slider };
        w.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var box = slider.GetVisualDescendants().OfType<TextBox>().Single();
        Assert.Contains("lcd", box.Classes);
        var edge = box.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_BorderElement");
        Assert.True(edge.CornerRadius.TopLeft > 0, "the corners are round");
        var shadows = Enumerable.Range(0, edge.BoxShadow.Count).Select(i => edge.BoxShadow[i]).ToList();
        Assert.Contains(shadows, s => s.IsInset);                      // the shade inside
        // V32 (Digital Groceries, 1 Dec 2026: "one level down and covered with glass", "not with embossed effect"): a hair of
        // light on the lip below and right, no light band inside (ValueScreenUnderGlassTests checks every Lightness step)
        Assert.Contains(shadows, s => !s.IsInset && s.OffsetX > 0 && s.OffsetY > 0 && s.Color.R > 0xC0);
        Assert.DoesNotContain(shadows, s => s.IsInset && s.Color.R > 0x80);
        Assert.Equal(0, edge.BorderThickness.Left);
        w.Close();
    }
}
