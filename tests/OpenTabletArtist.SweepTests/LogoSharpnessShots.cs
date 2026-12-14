using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Services;
using OpenTabletArtist.Tests;
using OpenTabletArtist.UiTests;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OtdInterop.Tests;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>TASKS #335 (Digital Groceries 14 Dec 2026, screenshot 19.10.28): the Digital Groceries mark on Home looked soft/blocky.
/// Renders Home, crops the mark and saves it (logo-mark.png) so its edges can be compared with a high-quality scaling of the logo.</summary>
public class LogoSharpnessShots
{
    static async Task Settle(Window w)
    {
        for (int i = 0; i < 10; i++) { await Task.Delay(30); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }

    internal static async Task<(WriteableBitmap? Frame, PixelRect Mark)> RenderHome()
    {
        _ = new ThemeViewModel();
        var session = new AppSession(FakeSession.Over(new FakeDaemonTransport(), new MemorySettingsFileStore()), new FakeLifecycle());
        var health = new HealthService(session, new FakeDeviceData(), new DriverConflictMonitor());
        var overview = new TabletsOverviewViewModel();
        var page = new DashboardViewModel(session, new DaemonStatusViewModel(session), new FakeDialogService(),
            navigateToTablet: (_, _) => { }, health, overview);
        overview.Tablets = new[] { new TabletOverviewItemViewModel("Wacom PTK-440", true, "Detected", "CONNECTED", () => { }, () => Task.CompletedTask) }.ToList();
        overview.HasTablets = true;
        var view = new DashboardView { DataContext = page };
        var w = new Window { Content = view, Width = 1000, Height = 700 };
        w.Show();
        await Settle(w);
        var mark = view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>().Single(r => r.Name == "DigitalGroceriesMark");
        var tl = mark.TranslatePoint(new Point(0, 0), w)!.Value;
        var frame = w.CaptureRenderedFrame();
        w.Close();
        return (frame as WriteableBitmap ?? (frame == null ? null : Copy(frame)), new PixelRect((int)Math.Round(tl.X), (int)Math.Round(tl.Y), 150, 150));
    }

    static WriteableBitmap Copy(Bitmap b)
    {
        var wb = new WriteableBitmap(b.PixelSize, b.Dpi, Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using var fb = wb.Lock();
        b.CopyPixels(new PixelRect(b.PixelSize), fb.Address, fb.RowBytes * b.PixelSize.Height, fb.RowBytes);
        return wb;
    }

    /// <summary>Share of the mark's pixels that sit between background and full logo colour (15–85 %). The app's default
    /// (low-quality) scaling picks the nearest of the logo's 512 px and leaves hard, blocky edges: about 4 % here. Smooth scaling
    /// blends the edges: about 10 %. Measured 14 Dec 2026.</summary>
    internal static double SmoothEdgeShare(Bitmap frame, PixelRect r)
    {
        var size = frame.PixelSize;
        var buf = new byte[size.Width * size.Height * 4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(buf, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { frame.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), buf.Length, size.Width * 4); }
        finally { handle.Free(); }
        var lum = new double[r.Width * r.Height];
        for (int y = 0; y < r.Height; y++)
            for (int x = 0; x < r.Width; x++)
            {
                int i = ((r.Y + y) * size.Width + r.X + x) * 4;
                lum[y * r.Width + x] = 0.114 * buf[i] + 0.587 * buf[i + 1] + 0.299 * buf[i + 2];
            }
        double lo = lum.Min(), hi = lum.Max();
        if (hi - lo < 1) return 0;
        return lum.Count(v => (v - lo) / (hi - lo) is > 0.15 and < 0.85) / (double)lum.Length;
    }

    [AvaloniaFact]
    public async Task The_mark_is_scaled_smoothly_not_blocky()
    {
        var (frame, r) = await RenderHome();
        Assert.NotNull(frame);
        var share = SmoothEdgeShare(frame!, r);
        Assert.True(share > 0.08, $"only {share:P1} of the mark's pixels are blended edges: the logo is scaled blocky (TASKS #335)");
    }

    [AvaloniaFact]
    public async Task Save_the_mark()
    {
        var (frame, r) = await RenderHome();
        Assert.NotNull(frame);
        var dir = Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-35-shots";
        Directory.CreateDirectory(dir);
        frame!.Save(Path.Combine(dir, "logo-home.png"));
        File.WriteAllText(Path.Combine(dir, "logo-rect.txt"), $"{r.X} {r.Y} {r.Width} {r.Height}");
    }
}
