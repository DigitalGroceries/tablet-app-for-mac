using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V32 (Digital Groceries, 1 Dec 2026: "Just check all app pages again and see in how many places there are generous empty
/// spaces while the font is microscopic"): no reading text is smaller than 12 - the detail and caption sizes, and every
/// TextBlock that sets its own size; section labels are plain words, not tiny spaced capitals.</summary>
public class ReadableTextSizeTests
{
    [Fact]
    public void No_reading_text_is_smaller_than_12()
    {
        var app = File.ReadAllText(Path.Combine(Root(), "OpenTabletArtist", "App.axaml"));
        foreach (var key in new[] { "TypeDetailSize", "TypeCaptionSize", "ContentFontSize" })
        {
            var m = Regex.Match(app, $@"x:Key=""{key}"">([0-9.]+)<");
            Assert.True(m.Success, key);
            Assert.True(double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) >= 12, $"{key} is {m.Groups[1].Value}");
        }
        var small = Directory.EnumerateFiles(Path.Combine(Root(), "OpenTabletArtist"), "*.axaml", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"<TextBlock\b[^>]*FontSize=""([0-9.]+)""").Cast<Match>()
                .Where(m => double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) < 12)
                .Select(m => Path.GetFileName(f) + ": " + Regex.Replace(m.Value, @"\s+", " ")))
            .ToList();
        Assert.True(small.Count == 0, "Text smaller than 12:\n" + string.Join("\n", small));
        var styles = File.ReadAllText(Path.Combine(Root(), "OpenTabletArtist", "Themes", "Styles.axaml"));
        var label = Regex.Match(styles, @"Selector=""TextBlock\.SectionLabel"">(.*?)</Style>", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains(@"Property=""LetterSpacing"" Value=""0""", label);
        Assert.Contains("ContentFontSize", label);
    }

    private static string Root([CallerFilePath] string f = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(f)!, "..", ".."));
}
