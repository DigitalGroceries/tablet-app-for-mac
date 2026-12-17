using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V35 #344a (test build 2, Digital Groceries 17 Dec 2026: 'the "Click a tablet to choose it...." is not translated as the
/// rest of the app'): the Home hint under the tablet cards and the "Add a new tablet" button were English in every language but
/// Spanish. Every language has its own text for them, and stays so.</summary>
public class TranslationLeftoversV35Tests
{
    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));

    private static string I18n => Path.Combine(RepoRoot(), "OpenTabletArtist", "Assets", "i18n");

    public static TheoryData<string> Keys => new() { "home.tablets_hint", "home.add_tablet" };

    [Theory]
    [MemberData(nameof(Keys))]
    public void Every_language_has_its_own_text(string key)
    {
        var en = (string?)JObject.Parse(File.ReadAllText(Path.Combine(I18n, "en.json")))[key];
        Assert.False(string.IsNullOrWhiteSpace(en));
        var files = Directory.GetFiles(I18n, "*.json").Where(f => Path.GetFileName(f) != "en.json").ToList();
        Assert.True(files.Count >= 12);
        foreach (var f in files)
        {
            var v = (string?)JObject.Parse(File.ReadAllText(f))[key];
            Assert.False(string.IsNullOrWhiteSpace(v), $"{Path.GetFileName(f)} has no {key}");
            Assert.True(v != en, $"{Path.GetFileName(f)}: {key} is still English");
        }
    }
}
