using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using OpenTabletArtist.Controls;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 #269 (Digital Groceries, 2 Dec 2026): "Every menu showing the keyboard combinations should be now following the LCD
/// sunken look with a green font in it."</summary>
public class KeyBoxLcdTests
{
    [AvaloniaFact]
    public void EveryShortcutBoxIsAGreenLcdScreen()
    {
        _ = new ThemeViewModel();
        var box = new KeyCaptureBox { Text = "⌥F13", Width = 200 };
        var w = new Window { Content = box, Width = 400, Height = 120 }; w.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("lcd", box.Classes);
        var green = Assert.IsAssignableFrom<ISolidColorBrush>(box.Foreground);
        Assert.True(green.Color.G > 0xC0 && green.Color.R < 0x80, $"shortcut colour {green.Color}");
        Assert.True(box.FontSize >= 16, $"font size {box.FontSize}");
        w.Close();
    }
}
