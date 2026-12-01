using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>Version 31 test build 3 (Digital Groceries, 1 Dec 2026): Home has "Tell a friend" right after "Credits and
/// licences"; it opens a frame in the app window with a text to copy and the address where the app is downloaded.</summary>
public class RecommendButtonTests
{
    const string Address = "https://digitalgroceries.github.io/tablet-app-for-mac/";

    [AvaloniaFact]
    public void The_button_follows_Credits_and_its_frame_holds_a_text_box_and_Copy()
    {
        var view = new AboutView();
        var credits = view.FindControl<Button>("CreditsButton")!;
        var recommend = view.FindControl<Button>("RecommendButton")!;
        var row = (Panel)credits.Parent!;
        Assert.Equal(row.Children.IndexOf(credits) + 1, row.Children.IndexOf(recommend));
        var frame = Assert.IsType<StackPanel>(Assert.IsType<Flyout>(Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(recommend)).Content);
        Assert.Contains(frame.Children, c => c is TextBox { Name: "RecommendText", IsReadOnly: true });
        Assert.Contains(frame.Children, c => c is Button { Name: "RecommendCopyButton" });
        Assert.Null(recommend.Flyout);   // test build 4: the code opens it, on the far left under Home
    }

    /// <summary>Test build 4 (the owner, 1 Dec 2026): the frame opens on the far left under Home, over the search box.</summary>
    [AvaloniaFact]
    public void The_frame_opens_over_the_search_box_when_the_window_has_one()
    {
        var search = new SettingSearchBox { Width = 440, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        var view = new AboutView();
        var w = new Window { Width = 1050, Height = 700, Content = new Grid { Children = { search, view } } };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var recommend = view.FindControl<Button>("RecommendButton")!;
        var frame = (Flyout)Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(recommend)!;
        recommend.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(frame.IsOpen);
        Assert.Same(search, frame.Target);
        Assert.Equal(PlacementMode.AnchorAndGravity, frame.Placement);
        // build 5 (the owner: "squished"): the frame is exactly as wide as the search box, nothing inside is cut off
        for (int i = 0; i < 4; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }
        var content = (Control)frame.Content!;
        var presenter = Avalonia.VisualTree.VisualExtensions.GetVisualAncestors(content).OfType<FlyoutPresenter>().First();
        presenter.UpdateLayout();
        Assert.Equal(search.Bounds.Width, presenter.Bounds.Width, 1.0);
        var copy = ((StackPanel)content).Children.OfType<Button>().Single();
        var right = Avalonia.VisualExtensions.TranslatePoint(copy, new Avalonia.Point(copy.Bounds.Width, 0), presenter)!.Value.X;
        Assert.True(right <= presenter.Bounds.Width - 1, $"Copy ends at {right:0}, the frame is {presenter.Bounds.Width:0} wide");
        var text = ((StackPanel)content).Children.OfType<TextBox>().Single();
        Assert.True(text.Bounds.Width <= presenter.Bounds.Width - 8, $"text {text.Bounds.Width:0} in a frame of {presenter.Bounds.Width:0}");
        frame.Hide();
        w.Close();
    }

    [Fact]
    public void Every_language_has_the_text_with_the_place_for_the_address_and_the_tablet_names()
    {
        var dir = Path.Combine(RepoRoot(), "OpenTabletArtist", "Assets", "i18n");
        var files = Directory.GetFiles(dir, "*.json");
        Assert.Equal(13, files.Length);
        foreach (var f in files)
        {
            var j = JsonDocument.Parse(File.ReadAllText(f)).RootElement;
            Assert.False(string.IsNullOrWhiteSpace(j.GetProperty("home.recommend").GetString()), f);
            var text = j.GetProperty("home.recommend.text").GetString()!;
            Assert.EndsWith("{url}", text);
            foreach (var name in new[] { "Wacom", "macOS 11", "Tablet App for Mac", "macOS 27 Golden Gate", "Wacom Intuos3", "Intuos4", "Intuos5", "Intuos Pro", "Intuos Bluetooth", "Bamboo Fun" })
                Assert.True(text.Contains(name), $"{Path.GetFileName(f)} lacks \"{name}\"");
            Assert.Equal(3, text.Split("\n\n").Length - 1);
        }
    }

    private static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));

    [Fact]
    public void The_address_is_the_website_front_page()
        => Assert.Equal(Address, OpenTabletArtist.Services.AppLinks.Download);
}
