using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V32 (Digital Groceries, 1 Dec 2026, Hover page: "I have found at least 2 On off switches that are not the way they
/// should be ... These 2"): every switch in the app reads "Off  switch  On" - the words are their own text on each side, so no
/// switch carries a word of its own (one word that changes, or none at all).</summary>
public class SwitchWordsTests
{
    [Fact]
    public void No_switch_carries_its_own_word()
    {
        var views = Path.Combine(RepoRoot(), "OpenTabletArtist");
        var bad = Directory.EnumerateFiles(views, "*.axaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "Themes" + Path.DirectorySeparatorChar))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"<ToggleSwitch\b[^>]*>", RegexOptions.Singleline)
                .Where(m => !m.Value.Contains("OnContent=\"\"") || !m.Value.Contains("OffContent=\"\""))
                .Select(m => Path.GetFileName(f) + ": " + Regex.Replace(m.Value, @"\s+", " ")))
            .ToList();
        Assert.True(bad.Count == 0, "Switches with their own words:\n" + string.Join("\n", bad));
    }

    [Fact]
    public void Every_switch_has_a_word_on_each_side()
    {
        var views = Path.Combine(RepoRoot(), "OpenTabletArtist");
        var bad = Directory.EnumerateFiles(views, "*.axaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "Themes" + Path.DirectorySeparatorChar))
            .SelectMany(f =>
            {
                var xaml = Regex.Replace(File.ReadAllText(f), @"<!--.*?-->", "", RegexOptions.Singleline);
                return Regex.Matches(xaml, @"<ToggleSwitch\b[^>]*/>", RegexOptions.Singleline)
                    .Where(m =>
                    {
                        var before = Regex.Matches(xaml[..m.Index], @"<(\w+)").LastOrDefault()?.Groups[1].Value;
                        var after = Regex.Match(xaml[(m.Index + m.Length)..], @"<(\w+)").Groups[1].Value;
                        // V36 item 57: the owner's Pen page design has one two-way CHOICE switch (Long press / Double press, the
                        // words beside it, stacked); it chooses between two options rather than turning something off and on.
                        if (m.Value.Contains("x:Name=\"PenV2PressSwitch\"")) return false;
                        return before != "TextBlock" || after != "TextBlock";
                    })

                    .Select(m => Path.GetFileName(f) + ": " + Regex.Replace(m.Value, @"\s+", " "));
            })
            .ToList();
        Assert.True(bad.Count == 0, "Switches without Off on the left and On on the right:\n" + string.Join("\n", bad));
    }

    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));
}
