using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using static OpenTabletArtist.SweepTests.Sweep;

namespace OpenTabletArtist.SweepTests;

/// <summary>Probe (V32, TASKS #257a): Rose's Home, Pen and Settings › Theme at Lightness 1 and 9.</summary>
public class V32RoseProbe
{
    [AvaloniaFact]
    public async Task Rose_at_lightness_1_and_9()
    {
        using var mac = UiPlatform.PretendMac();
        var dir = Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? "/tmp/rose-probe";
        Directory.CreateDirectory(dir);
        Environment.SetEnvironmentVariable("OTA_NO_PETALS", "1");
        try
        {
            foreach (var step in new[] { 0, 8 })
            {
                var tvm = V31ThemeShots.Choose(ThemeService.Anime);
                var w = new MainWindow { Width = 1030, Height = 1600 };
                w.Show(); await Settle(150);
                var vm = (MainViewModel)w.DataContext!;
                vm.Theme.SelectedTheme = vm.Theme.ThemeOptions.First(o => o.Id == ThemeService.Anime); await Settle(80);
                vm.Theme.PetalsEnabled = false;
                vm.Theme.Lightness = step; await Settle(80);
                await V31ThemeShots.ForEachPage(w, page =>
                {
                    for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
                    w.CaptureRenderedFrame()!.Save(Path.Combine(dir, $"rose-L{step + 1}-{page}.png"));
                    return Task.CompletedTask;
                });
                w.Close();
            }
        }
        finally { V31ThemeShots.Choose(ThemeService.Wacom); LightnessService.Set(0); }
    }
}
