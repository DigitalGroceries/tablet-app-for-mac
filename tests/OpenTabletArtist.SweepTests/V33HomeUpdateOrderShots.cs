using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V33 (Digital Groceries 2 Dec 2026): on Home, "'Check for updates' button moves under the button 'Earlier versions...'" and
/// "'Update automatically' moves above 'You have the latest version'". Output: v33-home-updates.png.</summary>
public class V33HomeUpdateOrderShots
{
    static string Dir => Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-33-shots";

    [AvaloniaFact]
    public async Task Earlier_then_Check_then_Automatic_then_the_status()
    {
        _ = new ThemeViewModel();
        var vm = new AboutViewModel { UpdateStatus = "You have the latest version." };
        var view = new AboutView { DataContext = vm };
        var w = new Window { Content = view, Width = 900, Height = 700 }; w.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        double Top(string name) => view.GetVisualDescendants().OfType<Control>().First(c => c.Name == name).TranslatePoint(new Point(0, 0), view)!.Value.Y;
        Assert.True(Top("EarlierVersionsButton") < Top("CheckForUpdatesButton"), "Check for updates is under Earlier versions");
        Assert.True(Top("CheckForUpdatesButton") < Top("UpdateAutomaticallyBox"));
        Assert.True(Top("UpdateAutomaticallyBox") < Top("UpdateStatusText"), "Update automatically is above the status line");
        Assert.True(Top("DonationButton") < Top("EarlierVersionsButton"));
        Directory.CreateDirectory(Dir);
        w.CaptureRenderedFrame()!.Save($"{Dir}/v33-home-updates.png");
        w.Close();
        await Task.CompletedTask;
    }
}
