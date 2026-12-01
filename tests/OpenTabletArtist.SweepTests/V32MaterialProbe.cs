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

/// <summary>V32 (TASKS #262): Home, Pen and Settings › Theme in the four material looks, on the step each starts on. Pictures to
/// $OTA_SHOTS_DIR (default /tmp/material-probe).</summary>
public class V32MaterialProbe
{
    [AvaloniaFact]
    public async Task Every_material_look()
    {
        using var mac = UiPlatform.PretendMac();
        var dir = Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? "/tmp/material-probe";
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var id in new[] { ThemeService.MetalLight, ThemeService.MetalDark, ThemeService.WoodLight, ThemeService.WoodDark })
            {
                V31ThemeShots.Choose(id);
                var w = new MainWindow { Width = 1030, Height = 1600 };
                w.Show(); await Settle(150);
                var vm = (MainViewModel)w.DataContext!;
                vm.Theme.SelectedTheme = vm.Theme.ThemeOptions.First(o => o.Id == id); await Settle(80);
                Assert.True(LightnessService.MaterialBackdrop(id) is not null, $"{id}: its picture is read");
                await V31ThemeShots.ForEachPage(w, page =>
                {
                    for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
                    w.CaptureRenderedFrame()!.Save(Path.Combine(dir, $"{id}-{page}.png"));
                    return Task.CompletedTask;
                });
                w.Close();
            }
        }
        finally { V31ThemeShots.Choose(ThemeService.Wacom); LightnessService.Set(0); }
    }
}
