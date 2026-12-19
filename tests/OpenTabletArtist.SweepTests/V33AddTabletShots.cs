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

        // V33 #302 (Digital Groceries 3 Dec 2026, his mockup): the Digital Groceries mark, bottom right, level with the tablet cards' end.
        var mark = view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>().Single(r => r.Name == "DigitalGroceriesMark");
        Assert.True(mark.IsEffectivelyVisible);
        Assert.True(mark.Bounds.Width >= 100);
        Assert.True(mark.TranslatePoint(new Point(0, 0), view)!.Value.X > view.Bounds.Width / 2, "the mark is on the right");
        Assert.NotNull(mark.OpacityMask);
        Assert.Equal(0.35, mark.Opacity, 3);   // "Try 50" (after 20% was too faint); V35 19 Dec 2026: "10% more transparent", then "another 5% extra transparency"
        var box = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "HomeTabletsBox");
        double Bottom(Visual v) => v.TranslatePoint(new Point(0, v.Bounds.Height), view)!.Value.Y;
        Assert.True(System.Math.Abs(Bottom(mark) - Bottom(box)) < 1.5, $"mark bottom {Bottom(mark)}, tablets frame bottom {Bottom(box)}");

        // V33 #306 (Digital Groceries 3 Dec 2026: "If more than 1 tablets are added to the app the app needs to display that message under the
        // Your tablets frame explaining the double click."): two tablets, so the line shows, under the frame.
        var hint = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "HomeTabletsHint");
        Assert.True(hint.IsEffectivelyVisible);
        Assert.Equal("Click a tablet to choose it, double-click to open its settings.", hint.Text);
        Assert.True(Top(hint) >= Bottom(box), $"hint top {Top(hint)}, frame bottom {Bottom(box)}");

        adds[0].Command!.Execute(null);
        Assert.Equal(1, added);
        var dir = System.Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-33-shots";
        System.IO.Directory.CreateDirectory(dir);
        w.CaptureRenderedFrame()!.Save(System.IO.Path.Combine(dir, "v33-add-tablet.png"));
        w.Close();
    }

    [AvaloniaFact]
    public async Task With_one_tablet_the_double_click_line_stays_hidden()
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
        var w = new Window { Content = view, Width = 1000, Height = 900 };
        w.Show();
        await Settle(w);
        Assert.False(view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "HomeTabletsHint").IsEffectivelyVisible);
        w.Close();
    }

    /// <summary>V33 #306, changed after Digital Groceries' build 9 test (3 Dec 2026: one click "switches to the tablet pen page which is not
    /// what I want"): one click on a card chooses that tablet and Home stays; a double-click opens it; the card's Forget button does neither.</summary>
    [AvaloniaFact]
    public async Task One_click_chooses_a_tablet_and_a_double_click_opens_it_but_its_buttons_keep_their_own_job()
    {
        _ = new ThemeViewModel();
        var session = new AppSession(FakeSession.Over(new FakeDaemonTransport(), new MemorySettingsFileStore()), new FakeLifecycle());
        var health = new HealthService(session, new FakeDeviceData(), new DriverConflictMonitor());
        var overview = new TabletsOverviewViewModel();
        var page = new DashboardViewModel(session, new DaemonStatusViewModel(session), new FakeDialogService(),
            navigateToTablet: (_, _) => { }, health, overview);
        int opened440 = 0, opened670 = 0, chose670 = 0, forgot = 0;
        overview.Tablets = new[]
        {
            new TabletOverviewItemViewModel("Wacom PTK-440", true, "Detected", "CONNECTED", () => opened440++, () => { forgot++; return Task.CompletedTask; }, choose: () => { }),
            new TabletOverviewItemViewModel("Wacom PTK-670", false, "Not detected", null, () => opened670++, () => Task.CompletedTask, choose: () => chose670++),
        }.ToList();
        overview.HasTablets = true;
        var view = new DashboardView { DataContext = page };
        var w = new Window { Content = view, Width = 1000, Height = 900 };
        w.Show();
        await Settle(w);

        void Click(Visual v, int count = 1)
        {
            var p = v.TranslatePoint(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2), w)!.Value;
            for (int i = 0; i < count; i++)
            {
                w.MouseDown(p, Avalonia.Input.MouseButton.Left);
                w.MouseUp(p, Avalonia.Input.MouseButton.Left);
            }
        }
        var names = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == "Wacom PTK-670").ToList();
        Click(names[0]);
        await Settle(w);
        Assert.Equal(1, chose670);
        Assert.Equal(0, opened670);                      // one click: chosen, Home stays
        Click(names[0], 2);
        await Settle(w);
        Assert.Equal(1, opened670);                      // a double-click opens it

        var forget = view.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ForgetTabletButton" && b.IsEffectivelyVisible);
        Click(forget);
        await Settle(w);
        Assert.Equal(0, opened440);                      // the Forget button doesn't open the tablet too
        Assert.Equal("Not found. Double-click to see what to try.", overview.Tablets[1].NotFoundHint);
        w.Close();
    }

    /// <summary>V33 #309 (Digital Groceries 3 Dec 2026: "Make the selected tablet name font in Yellow when sellected."): the tablet the Tablet page
    /// is on has its name in the attention yellow; the other doesn't. Output: v33-selected-tablet.png.</summary>
    [AvaloniaFact]
    public async Task The_selected_tablet_name_is_yellow()
    {
        _ = new ThemeViewModel();
        var session = new AppSession(FakeSession.Over(new FakeDaemonTransport(), new MemorySettingsFileStore()), new FakeLifecycle());
        var health = new HealthService(session, new FakeDeviceData(), new DriverConflictMonitor());
        var overview = new TabletsOverviewViewModel();
        var page = new DashboardViewModel(session, new DaemonStatusViewModel(session), new FakeDialogService(),
            navigateToTablet: (_, _) => { }, health, overview);
        overview.Tablets = new[]
        {
            new TabletOverviewItemViewModel("Wacom PTK-440", true, "Detected", "CONNECTED", () => { }, () => Task.CompletedTask),
            new TabletOverviewItemViewModel("Wacom PTH-460", false, "Not detected", null, () => { }, () => Task.CompletedTask),
        }.ToList();
        overview.HasTablets = true;
        overview.Tablets[1].IsSelected = true;
        var view = new DashboardView { DataContext = page };
        var w = new Window { Content = view, Width = 1000, Height = 900 };
        w.Show();
        await Settle(w);
        var names = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "TabletNameText").ToList();
        Assert.Equal(2, names.Count);
        Assert.False(names[0].Classes.Contains("selected"));
        Assert.True(names[1].Classes.Contains("selected"));
        var yellow = (Avalonia.Media.ISolidColorBrush)Application.Current!.FindResource("AttentionTextBrush")!;
        Assert.Equal(yellow.Color, ((Avalonia.Media.ISolidColorBrush)names[1].Foreground!).Color);
        Assert.NotEqual(yellow.Color, ((Avalonia.Media.ISolidColorBrush)names[0].Foreground!).Color);
        var dir = System.Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-33-shots";
        System.IO.Directory.CreateDirectory(dir);
        w.CaptureRenderedFrame()!.Save(System.IO.Path.Combine(dir, "v33-selected-tablet.png"));
        w.Close();
    }
}
