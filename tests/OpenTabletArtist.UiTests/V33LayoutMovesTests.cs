using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 #300 and #301 (Digital Groceries 3 Dec 2026).</summary>
public class V33LayoutMovesTests
{
    /// <summary>#301: "These 3 buttons need to be moved up and next to the Pen, Keyboard and Mapping buttons."</summary>
    [AvaloniaFact]
    public void OptionsHelpAndReport_SitOnTheTabRow_RightOfTheTabs()
    {
        var view = new TabletDetailView { DataContext = new TabletDetailViewModel() };
        var w = new Window { Content = view, Width = 1300, Height = 800 };
        w.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var rail = view.FindControl<WrapPanel>("TabRail")!;
        var bar = view.FindControl<StackPanel>("WacomBottomBar")!;
        Assert.Same(rail.Parent, bar.Parent);                              // one row
        var railBox = rail.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value;
        var barBox = bar.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value;
        Assert.True(barBox.X > railBox.X, "the buttons are to the right of the tabs");
        Assert.True(System.Math.Abs((barBox.Y + bar.Bounds.Height / 2) - (railBox.Y + rail.Bounds.Height / 2)) < rail.Bounds.Height,
            "the buttons are level with the tabs");
        Assert.Equal(new[] { "Options…", "?", "Report a problem or send a recommendation…" },
            bar.Children.OfType<Button>().Select(b => b.Content?.ToString()).ToArray());
        w.Close();
    }

    /// <summary>#300: "The font colour on the text 'Check for updates now' on the Home page should be changed to yellow just like in
    /// the button 'Tell a friend'."</summary>
    [AvaloniaFact]
    public void CheckForUpdates_HasTellAFriendsYellow()
    {
        var view = new AboutView { DataContext = new AboutViewModel() };
        var w = new Window { Content = view, Width = 1000, Height = 700 };
        w.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var check = view.FindControl<TextBlock>("CheckForUpdatesText")!;
        var friend = view.FindControl<TextBlock>("RecommendLabelText")!;
        Assert.False(string.IsNullOrEmpty(check.Text));
        Assert.Equal(friend.Foreground?.ToString(), check.Foreground?.ToString());
        Assert.Equal(view.FindControl<Button>("RecommendButton")!.Background?.ToString(),
            view.FindControl<Button>("CheckForUpdatesButton")!.Background?.ToString());   // and its fill, so it reads in every look
        w.Close();
    }
}
