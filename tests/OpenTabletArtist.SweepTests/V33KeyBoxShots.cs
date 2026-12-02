using System.IO;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using OpenTabletArtist.Controls;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V33 #269 (Digital Groceries, 2 Dec 2026): the Touch Ring shortcut boxes as green LCD screens, dark and light look.
/// Output: v33-key-boxes-dark.png, v33-key-boxes-light.png.</summary>
public class V33KeyBoxShots
{
    static string Dir => System.Environment.GetEnvironmentVariable("OTA_SHOTS") ?? Sweep.ShotsRoot;

    static Control Row(string label, string keys)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), ColumnSpacing = 8, Margin = new Avalonia.Thickness(0, 4) };
        g.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.SemiBold, MinWidth = 110, VerticalAlignment = VerticalAlignment.Center });
        var b = new KeyCaptureBox { Text = keys, Width = 200 }; Grid.SetColumn(b, 1); g.Children.Add(b);
        return g;
    }

    [AvaloniaTheory]
    [InlineData(0, "dark")]
    [InlineData(8, "light")]
    public void Ring_key_boxes(int lightness, string name)
    {
        Directory.CreateDirectory(Dir);
        _ = new ThemeViewModel();
        LightnessService.Set(lightness);
        try
        {
            var panel = new StackPanel { Margin = new Avalonia.Thickness(20), Children =
            {
                new TextBlock { Text = "Turning the ring sends the keys below, once every 15°.", Margin = new Avalonia.Thickness(0, 0, 0, 6) },
                Row("Clockwise", "⌥F13"), Row("Anticlockwise", "⌥F14"),
                Row("Clockwise", "⌘="), Row("Anticlockwise", "⌘-"),
                Row("Clockwise", "⇧]"), Row("Anticlockwise", "⇧["),
            }};
            var w = new Window { Content = panel, Width = 420, Height = 330, Background = Avalonia.Application.Current!.FindResource("SunkenPanelBrush") as IBrush };
            w.Show();
            RadialSpotShots.Settle(w);
            w.CaptureRenderedFrame()!.Save($"{Dir}/v33-key-boxes-{name}.png");
            w.Close();
        }
        finally { LightnessService.Set(0); }
    }
}
