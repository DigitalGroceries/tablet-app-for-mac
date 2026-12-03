using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V32 (Digital Groceries, 1 Dec 2026, screenshot of Home: "This font at the bottom is way too small to read. Enlarge it
/// to match the font above it."): the line "Tablet App for Mac is a free, artist-friendly tablet app. Version N." is drawn in
/// the same size and colour as the update line above it.</summary>
public class AboutLineSizeTests
{
    [AvaloniaFact]
    public void The_about_line_matches_the_update_line_above_it()
    {
        var view = new AboutView { DataContext = new AboutViewModel() };
        var w = new Window { Content = view, Width = 1000, Height = 700 };
        w.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var about = view.FindControl<TextBlock>("AboutLine")!;
        var status = view.FindControl<TextBlock>("UpdateStatusText")!;
        Assert.Equal(status.FontSize, about.FontSize);
        Assert.True(about.FontSize >= 12, $"about line {about.FontSize}");
        Assert.Equal(status.Foreground?.ToString(), about.Foreground?.ToString());
        w.Close();
    }
    /// <summary>V32 (Digital Groceries, 1 Dec 2026: "Make the app version to be written in a new line."): the version is on its
    /// own line, so it never wraps in the middle ("Version" / "32 test.").</summary>
    [AvaloniaFact]
    public void The_version_is_on_its_own_line()
    {
        var vm = new AboutViewModel();
        var lines = vm.AboutLineText.Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.Equal(vm.AboutBlurb.TrimEnd(), lines[0]);
        Assert.Equal(vm.AppVersionSentence, lines[1]);
    }

    /// <summary>V33 (Digital Groceries, 3 Dec 2026: "Change the Home page text describing the current app version to font colour
    /// green."): the version line is green (Home's CONNECTED green), the same size as the sentence above it, on its own line.</summary>
    [AvaloniaFact]
    public void The_version_line_is_green()
    {
        var vm = new AboutViewModel();
        var view = new AboutView { DataContext = vm };
        var w = new Window { Content = view, Width = 1000, Height = 700 };
        w.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var about = view.FindControl<TextBlock>("AboutLine")!;
        var version = view.FindControl<TextBlock>("AboutVersionLine")!;
        Assert.Equal(vm.AppVersionSentence, version.Text);
        Assert.Equal(vm.AboutBlurb, about.Text);
        Assert.Equal(about.FontSize, version.FontSize);
        Assert.True(view.TryFindResource("ConnectedTextBrush", view.ActualThemeVariant, out var green));
        Assert.Equal(green?.ToString(), version.Foreground?.ToString());
        w.Close();
    }
}
