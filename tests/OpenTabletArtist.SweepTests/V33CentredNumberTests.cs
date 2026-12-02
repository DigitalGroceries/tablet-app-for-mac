using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OpenTabletArtist.Controls;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V33 #271 (Digital Groceries, 2 Dec 2026): "All toggle numbers are off centre from their circles. Make them centred."
/// Renders the step badges (26 px) and the ring's centre button (44 px) and measures where the digit's ink is.</summary>
public class V33CentredNumberTests
{
    static string Dir => System.Environment.GetEnvironmentVariable("OTA_SHOTS") ?? Sweep.ShotsRoot;

    /// <summary>Left-right: the middle of the dark pixels' weight (what the eye goes by; Digital Groceries 2 Dec: a "1" looked right of centre). Up-down: the middle of the box round them. The digit is the dark pixels inside a light disc drawn on a light-grey window.</summary>
    static (double x, double y) InkCentre(WriteableBitmap bmp, PixelRect area)
    {
        using var fb = bmp.Lock();
        var bytes = new byte[fb.RowBytes * fb.Size.Height];
        System.Runtime.InteropServices.Marshal.Copy(fb.Address, bytes, 0, bytes.Length);
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1; double sx = 0; int n = 0;
        for (int y = area.Y; y < area.Bottom; y++)
        for (int x = area.X; x < area.Right; x++)
        {
            int i = y * fb.RowBytes + x * 4;
            int lum = (bytes[i] + bytes[i + 1] + bytes[i + 2]) / 3;
            if (lum < 90) { sx += x + 0.5; n++; if (x < x0) x0 = x; if (y < y0) y0 = y; if (x > x1) x1 = x; if (y > y1) y1 = y; }
        }
        return (sx / n, (y0 + y1 + 1) / 2.0);
    }

    [AvaloniaTheory]
    [InlineData("1", 34, 17.0)]
    [InlineData("2", 34, 17.0)]
    [InlineData("3", 34, 17.0)]
    [InlineData("4", 34, 17.0)]
    [InlineData("1", 26, 14.0)]
    [InlineData("2", 26, 14.0)]
    [InlineData("3", 26, 14.0)]
    [InlineData("4", 26, 14.0)]
    [InlineData("1", 34, 16.0)]
    [InlineData("1", 44, 20.0)]
    [InlineData("4", 44, 20.0)]
    public void The_number_sits_in_the_middle_of_its_circle(string digit, int size, double font)
    {
        Directory.CreateDirectory(Dir);
        _ = new ThemeViewModel();
        var badge = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2.0), Background = new SolidColorBrush(Color.Parse("#E4E4E4")),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Child = new CentredNumber { Text = digit, FontSize = font, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#141414")) },
        };
        var w = new Window { Content = badge, Width = 100, Height = 100, Background = new SolidColorBrush(Color.Parse("#E4E4E4")) };
        w.Show();
        RadialSpotShots.Settle(w);
        var frame = w.CaptureRenderedFrame()!;
        frame.Save($"{Dir}/v33-centred-{size}-{digit}.png");
        using var ms = new MemoryStream(); frame.Save(ms); ms.Position = 0;
        var bmp = WriteableBitmap.Decode(ms);
        var scale = bmp.PixelSize.Width / w.Width;
        var (cx, cy) = InkCentre(bmp, new PixelRect(0, 0, (int)(size * scale), (int)(size * scale)));
        double mid = size * scale / 2.0;
        Assert.True(System.Math.Abs(cx - mid) <= 0.75 * scale && System.Math.Abs(cy - mid) <= 0.75 * scale,
            $"'{digit}' in {size} px circle: ink centre ({cx / scale:F2}, {cy / scale:F2}), circle centre ({size / 2.0}, {size / 2.0})");
        w.Close();
    }
}
