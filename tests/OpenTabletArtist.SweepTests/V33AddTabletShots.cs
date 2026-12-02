using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Services;
using OpenTabletArtist.Tests;
using OpenTabletArtist.UiTests;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OtdInterop;
using OtdInterop.Tests;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V33 #279 (Digital Groceries, 2 Dec 2026): Home's tablet card has an "Add a new tablet" button between the CONNECTED line and
/// "Forget this tablet", so another model can be set up without unplugging or forgetting this one. It opens the existing "Choose your
/// tablet" (MainViewModel.ChooseTablet), and shows on the first card only. Output: v33-add-tablet.png.</summary>
public class V33AddTabletShots
{
    static async Task Settle(Window w)
    {
        for (int i = 0; i < 10; i++) { await Task.Delay(30); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }

    [AvaloniaFact]
    public async Task The_first_card_has_Add_a_new_tablet_between_its_status_and_Forget()
    {
        _ = new ThemeViewModel();
        var session = new AppSession(FakeSession.Over(new FakeDaemonTransport(), new MemorySettingsFileStore()), new FakeLifecycle());
        var health = new HealthService(session, new FakeDeviceData(), new DriverConflictMonitor());
        var overview = new TabletsOverviewViewModel();
        var page = new DashboardViewModel(session, new DaemonStatusViewModel(session), new FakeDialogService(),
            navigateToTablet: (_, _) => { }, health, overview);
        int added = 0;
        overview.Tablets = new[]
        {
            new TabletOverviewItemViewModel("Wacom PTK-440", true, "Detected", "CONNECTED", () => { }, () => Task.CompletedTask,
                addTablet: () => { added++; return Task.CompletedTask; }),
            new TabletOverviewItemViewModel("Wacom PTK-670", false, "Not detected", null, () => { }, () => Task.CompletedTask),
        }.ToList();
        overview.HasTablets = true;
        var view = new DashboardView { DataContext = page };
        var w = new Window { Content = view, Width = 1000, Height = 900 };
        w.Show();
        await Settle(w);

        var adds = view.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "AddTabletButton").ToList();
        Assert.Equal(2, adds.Count);
        Assert.True(adds[0].IsEffectivelyVisible);
        Assert.False(adds[1].IsEffectivelyVisible);                   // once, on the first card
        Assert.Equal("Add a new tablet", adds[0].Content?.ToString());

        var status = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "TabletStatusText");
        var forget = view.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ForgetTabletButton");
        double Top(Visual v) => v.TranslatePoint(new Point(0, 0), view)!.Value.Y;
        Assert.True(Top(status) < Top(adds[0]) && Top(adds[0]) < Top(forget), $"status {Top(status)}, add {Top(adds[0])}, forget {Top(forget)}");

        adds[0].Command!.Execute(null);
        Assert.Equal(1, added);
        var dir = System.Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-33-shots";
        System.IO.Directory.CreateDirectory(dir);
        w.CaptureRenderedFrame()!.Save(System.IO.Path.Combine(dir, "v33-add-tablet.png"));
        w.Close();
    }
}
