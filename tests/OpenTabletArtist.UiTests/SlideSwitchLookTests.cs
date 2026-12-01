using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V32 (Digital Groceries, 1 Dec 2026, his picture of a hardware slide switch: "Change these to look similar to this"):
/// every On/Off switch is a black slot with a chrome lever - no lamps.</summary>
public class SlideSwitchLookTests
{
    [AvaloniaFact]
    public void A_switch_is_a_black_slot_with_a_chrome_lever_and_no_lamps()
    {
        var sw = new ToggleSwitch { OnContent = "", OffContent = "", IsChecked = false };
        var w = new Window { Width = 200, Height = 80, Content = sw };
        w.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var slot = sw.GetVisualDescendants().OfType<Border>().First(b => b.Name == "OuterBorder");
        var stops = ((IGradientBrush)slot.Background!).GradientStops;
        Assert.All(stops, s => Assert.True(s.Color.R < 0x20, $"the slot is black, found {s.Color}"));
        var lever = sw.GetVisualDescendants().OfType<Ellipse>().First(e => e.Name == "SwitchKnobOff");
        Assert.Equal(18, lever.Width);
        Assert.IsAssignableFrom<IGradientBrush>(lever.Fill);
        var onSlot = sw.GetVisualDescendants().OfType<Border>().First(b => b.Name == "SwitchKnobBounds");
        // no lamps or other marks in the slot (Digital Groceries, 1 Dec 2026: "just the buttons layout")
        Assert.Null(slot.Child); Assert.Null(onSlot.Child);
        sw.IsChecked = true;
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.Equal(1, onSlot.Opacity);
        Assert.All(((IGradientBrush)onSlot.Background!).GradientStops, s => Assert.True(s.Color.R < 0x20, $"the slot stays black when On, found {s.Color}"));
        w.Close();
    }
}
