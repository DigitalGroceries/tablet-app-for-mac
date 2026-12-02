using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V33 #280 (Digital Groceries, 2 Dec 2026, screenshot of the Centre button's open list: it "blurs with the menu behind it. It needs
/// outline or different colour"): an open drop-down list has an edge and a fill that differ from the page. Output: v33-dropdown-dark.png.</summary>
public class V33DropDownShots
{
    static string Dir => Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-33-shots";

    [AvaloniaFact]
    public void An_open_list_stands_out_from_the_page()
    {
        const string look = "dark";   // the app's own look; this test window does not switch looks
        var theme = new ThemeViewModel();
        var page = new Border { Background = (IBrush)Avalonia.Application.Current.FindResource(Avalonia.Application.Current.ActualThemeVariant, "WacomPaneBrush")!, Padding = new Avalonia.Thickness(20) };
        var box = new ComboBox { ItemsSource = new[] { "Next mode", "Do nothing", "Keyboard shortcut…", "Left click", "Right click", "Middle click" }, SelectedIndex = 0, Width = 220 };
        page.Child = new StackPanel { Children = { new TextBlock { Text = "Centre button" }, box } };
        var w = new Window { Content = page, Width = 420, Height = 320 }; w.Show();
        box.IsDropDownOpen = true;
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var popup = box.GetVisualDescendants().OfType<Popup>().First();
        var border = popup.Child as Border ?? ((Visual)popup.Child!).GetVisualDescendants().OfType<Border>().First(b => b.Name == "PopupBorder");
        Assert.Equal(1, border.BorderThickness.Top);
        var edge = ((ISolidColorBrush)border.BorderBrush!).Color;
        var fill = ((ISolidColorBrush)border.Background!).Color;
        var pane = ((ISolidColorBrush)page.Background!).Color;
        Assert.NotEqual(pane, fill);
        Assert.True(LightnessService.Contrast(edge, pane) >= 1.8, $"edge {edge} on page {pane}");
        Directory.CreateDirectory(Dir);
        w.CaptureRenderedFrame()!.Save($"{Dir}/v33-dropdown-{look}.png");
        box.IsDropDownOpen = false;
        w.Close();
    }
}
