using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>Version 31 test build 3 (Digital Groceries, 1 Dec 2026): Home has "Recommend to a friend" right after "Credits and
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
        var frame = Assert.IsType<StackPanel>(Assert.IsType<Flyout>(recommend.Flyout).Content);
        Assert.Contains(frame.Children, c => c is TextBox { Name: "RecommendText", IsReadOnly: true });
        Assert.Contains(frame.Children, c => c is Button { Name: "RecommendCopyButton" });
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
