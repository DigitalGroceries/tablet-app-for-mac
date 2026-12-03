using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Services;
using OpenTabletArtist.Tests;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OtdInterop;
using OtdInterop.Tests;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V32 (Digital Groceries, 1 Dec 2026): "when the pen hovers anywhere in the 'Your tablets' sunken frame ... the same message
/// apears 'Double click to open this tablets setting'. This message shouldnt be showing when I hoover over the red button". The hint
/// shows over the card, but not over its buttons (Forget this tablet, and the big "keys not set up" button).</summary>
public class HomeCardHintTests
{
    static async Task Settle(Window w)
    {
        for (int i = 0; i < 10; i++) { await Task.Delay(30); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }

    /// <summary>On the real Home card both buttons switch the hint off.</summary>
    [AvaloniaFact]
    public async Task The_cards_buttons_switch_the_hint_off()
    {
        var session = new AppSession(FakeSession.Over(new FakeDaemonTransport(), new MemorySettingsFileStore()), new FakeLifecycle());
        var health = new HealthService(session, new FakeDeviceData(), new DriverConflictMonitor());
        var overview = new TabletsOverviewViewModel();
        var page = new DashboardViewModel(session, new DaemonStatusViewModel(session), new FakeDialogService(),
            navigateToTablet: (_, _) => { }, health, overview);
        overview.Tablets = new[]
        {
            new TabletOverviewItemViewModel("Wacom PTK-440", true, "Detected", "CONNECTED", () => { }, () => Task.CompletedTask,
                keysNotSetUp: 6, openExpressKeys: () => { }),
        }.ToList();
        overview.HasTablets = true;
        var view = new DashboardView { DataContext = page };
        var w = new Window { Content = view, Width = 1000, Height = 900 };
        w.Show();
        await Settle(w);
        var card = view.GetVisualDescendants().OfType<Control>().First(c => ToolTip.GetTip(c) is string s && s.StartsWith("Click to choose"));
        Assert.True(ToolTip.GetServiceEnabled(card));
        foreach (var name in new[] { "ForgetTabletButton", "KeysNotSetUpLink" })
        {
            var button = view.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
            Assert.True(button.GetVisualAncestors().Contains(card), $"{name} is on the card");
            Assert.False(ToolTip.GetServiceEnabled(button), $"{name} shows the card's click hint");
        }
        w.Close();
    }

    /// <summary>What that does: a hint on a card shows over the card, and over a button on it only while the button lets it.</summary>
    [AvaloniaFact]
    public async Task A_button_that_switches_hints_off_does_not_show_its_cards_hint()
    {
        foreach (var off in new[] { false, true })
        {
            var button = new Button { Content = "Forget this tablet", Width = 120, Height = 30, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
            if (off) ToolTip.SetServiceEnabled(button, false);
            var card = new Border { Padding = new Thickness(50), Child = button, Background = Avalonia.Media.Brushes.Gray,
                                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
            ToolTip.SetTip(card, "Click to choose this tablet, double-click to open its settings"); ToolTip.SetShowDelay(card, 0);
            var w = new Window { Width = 500, Height = 200, Content = card }; w.Show();
            await Settle(w);
            w.MouseMove(new Point(480, 10)); await Settle(w);
            w.MouseMove(new Point(110, 100)); await Settle(w);
            Assert.True(button.IsPointerOver);
            Assert.Equal(!off, ToolTip.GetIsOpen(card));
            w.MouseMove(new Point(480, 10)); await Settle(w);
            w.MouseMove(new Point(20, 20)); await Settle(w);
            Assert.True(ToolTip.GetIsOpen(card), "the hint still shows over the card itself");
            w.Close();
        }
    }

    /// <summary>Build 3 (his screenshot): the pen crosses the card first, so the hint is already open when it reaches the red
    /// button. On the real Home card it closes there, and comes back over the card.</summary>
    [AvaloniaFact]
    public async Task The_hint_already_open_over_the_card_closes_on_the_red_button()
    {
        var session = new AppSession(FakeSession.Over(new FakeDaemonTransport(), new MemorySettingsFileStore()), new FakeLifecycle());
        var health = new HealthService(session, new FakeDeviceData(), new DriverConflictMonitor());
        var overview = new TabletsOverviewViewModel();
        var page = new DashboardViewModel(session, new DaemonStatusViewModel(session), new FakeDialogService(),
            navigateToTablet: (_, _) => { }, health, overview);
        overview.Tablets = new[]
        {
            new TabletOverviewItemViewModel("Wacom PTK-440", true, "Detected", "CONNECTED", () => { }, () => Task.CompletedTask),
        }.ToList();
        overview.HasTablets = true;
        var view = new DashboardView { DataContext = page };
        var w = new Window { Content = view, Width = 1000, Height = 900 };
        w.Show();
        for (int i = 0; i < 5; i++) await Settle(w);
        var card = view.GetVisualDescendants().OfType<Control>().First(c => ToolTip.GetTip(c) is string s && s.StartsWith("Click to choose"));
        ToolTip.SetShowDelay(card, 0);
        var forget = view.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ForgetTabletButton");
        var name = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "TabletNameText");
        Point At(Visual v) => v.TranslatePoint(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2), w)!.Value;

        w.MouseMove(At(name)); await Settle(w);
        Assert.True(ToolTip.GetIsOpen(card), "the hint shows over the card");
        w.MouseMove(At(forget)); await Settle(w);
        Assert.True(forget.IsPointerOver);
        Assert.False(ToolTip.GetIsOpen(card), "the hint stays open over the red button");
        w.MouseMove(At(name)); await Settle(w);
        Assert.NotNull(ToolTip.GetTip(card));   // given back over the card
        w.Close();
    }
}
