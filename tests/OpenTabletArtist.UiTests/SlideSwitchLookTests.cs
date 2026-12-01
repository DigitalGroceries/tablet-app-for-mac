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
/// every On/Off switch is a black slot with a chrome lever and three lamps that light while it is On.</summary>
public class SlideSwitchLookTests
{
    [AvaloniaFact]
    public void A_switch_is_a_black_slot_with_a_chrome_lever_and_lamps_lit_only_when_on()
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
        var lampsOn = sw.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Classes.Contains("lampsOn"));
        var lampsOff = sw.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Classes.Contains("lampsOff"));
        var onSlot = sw.GetVisualDescendants().OfType<Border>().First(b => b.Name == "SwitchKnobBounds");
        Assert.Equal(0, onSlot.Opacity); Assert.Equal(1, slot.Opacity);   // Off: the slot with the dark lamps shows
        Assert.All(lampsOff.Children.OfType<Ellipse>(), e => Assert.True(((ISolidColorBrush)e.Fill!).Color.R < 0x40, "dark lamps while Off"));
        sw.IsChecked = true;
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.Equal(1, onSlot.Opacity); Assert.Equal(0, slot.Opacity);   // On: the slot with the lit lamps shows
        Assert.IsAssignableFrom<IGradientBrush>(onSlot.Background);
        Assert.All(lampsOn.Children.OfType<Ellipse>(), e => Assert.True(((ISolidColorBrush)e.Fill!).Color.R > 0xC0, "lit lamps while On"));
        w.Close();
    }
}
