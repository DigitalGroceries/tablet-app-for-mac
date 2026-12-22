using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Digital Groceries' rule (25 Nov 2026): wherever we say what the app was tested with, we name every tablet it was
/// tested with, ours and the ones people using the app have told us work. The manual and the README have named them since
/// Version 30, but the first lines of the website's Home still said "Tested with a Wacom Intuos4", and at the first
/// correction only the list lower on that page was changed, not that sentence: nothing made anyone look at every place.
///
/// The list is kept in ONE place: the table under "Tested system and tablet" in the app's manual. This suite fails while
/// any other place that says what the app was tested with does not name every tablet in that table: the README's table,
/// the manual's first lines, the website's Home, its llms.txt and its Help page. On Home the sentence at the top names
/// the families only ("Intuos5": Digital Groceries, 26 Nov 2026, the family is enough there) and the sentence under the list
/// lower down gives every tablet with its model number. To add a tablet: add its row to the manual's table, then follow
/// the failing tests.</summary>
public class SiteTestedTabletsTests
{
    const string Where = " (the list is the table under 'Tested system and tablet' in OpenTabletArtist/Assets/manual/manual.md)";

    static string Root()
    {
        var d = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "site", "build_site.py"))) d = d.Parent;
        Assert.NotNull(d);
        return d!.FullName;
    }

    static string Read(params string[] parts) => File.ReadAllText(Path.Combine(new[] { Root() }.Concat(parts).ToArray()));
    static string Manual => Read("OpenTabletArtist", "Assets", "manual", "manual.md");
    static string Home => Read("site", "src", "index.html");

    /// <summary>The rows of the first table under a "## heading" of a Markdown file: tablet, model, what it was tested with.</summary>
    static List<(string Tablet, string Model, string With)> Table(string markdown, string heading, string file)
    {
        var lines = markdown.Replace("\r", "").Split('\n');
        int at = System.Array.IndexOf(lines, heading);
        Assert.True(at >= 0, $"{file} has no '{heading}' heading.");
        var rows = new List<(string, string, string)>();
        bool inTable = false;
        foreach (var line in lines.Skip(at + 1))
        {
            if (line.StartsWith("## ")) break;
            if (!line.StartsWith("|")) { if (inTable) break; continue; }
            inTable = true;
            var cells = line.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
            if (cells.Length < 3 || cells[0] == "Tablet" || cells[0].All(ch => ch is '-' or ':' or ' ')) continue;
            rows.Add((cells[0], cells[1], cells[2]));
        }
        return rows;
    }

    /// <summary>The tablets people using the app have told us work: the one list everything else is checked against.</summary>
    static List<(string Tablet, string Model, string With)> ByUsers
    {
        get
        {
            var rows = Table(Manual, "## Tested system and tablet", "The manual");
            Assert.True(rows.Count > 0, "The manual's 'Tested system and tablet' has no table of tablets.");
            return rows;
        }
    }

    /// <summary>The tablet the app is made and tested with by us, from the manual's "Our own test system" line.</summary>
    static (string Tablet, string Model) Ours
    {
        get
        {
            var m = Regex.Match(Manual, @"^Our own test system: .*?Wacom (.+?) \(([A-Z]+-\d+[A-Z]*)\)", RegexOptions.Multiline);
            Assert.True(m.Success, "The manual's 'Tested system and tablet' no longer starts with 'Our own test system: ... Wacom <tablet> (<model>)'.");
            return (m.Groups[1].Value, m.Groups[2].Value);
        }
    }

    static void NamesEveryModel(string text, string place, bool ours = true)
    {
        if (ours) Assert.True(text.Contains(Ours.Model), $"{place} does not name our own test tablet, the {Ours.Tablet} ({Ours.Model}).{Where}");
        foreach (var t in ByUsers)
            Assert.True(text.Contains(t.Model), $"{place} says what the app was tested with but does not name the {t.Tablet} ({t.Model}).{Where}");
    }

    [Fact]
    public void The_manual_has_the_list_with_a_model_number_for_every_tablet()
    {
        Assert.Matches(@"^[A-Z]{2,4}-\d{2,4}[A-Z]*$", Ours.Model);
        foreach (var t in ByUsers)
        {
            Assert.True(Regex.IsMatch(t.Model, @"^[A-Z]{2,4}-\d{2,4}[A-Z]*$"), $"The manual's table: '{t.Model}' ({t.Tablet}) is not a model number such as PTK-640.");
            Assert.False(string.IsNullOrWhiteSpace(t.With), $"The manual's table does not say which version the {t.Tablet} was tested with.");
        }
        Assert.DoesNotContain(ByUsers, t => t.Model == Ours.Model);   // ours has its own line above the table
        Assert.Equal(ByUsers.Count, ByUsers.Select(t => t.Model).Distinct().Count());
    }

    [Fact]
    public void The_READMEs_table_is_the_manuals_list_and_our_own_tablet()
    {
        var readme = Table(Read("README.md"), "## Tablets users have tested", "README.md");
        var ours = readme.Where(r => r.With.Contains("our own tablet")).ToList();
        Assert.True(ours.Count == 1 && ours[0].Tablet == Ours.Tablet && ours[0].Model == Ours.Model,
            $"README.md's table should have one row for our own tablet, the {Ours.Tablet} ({Ours.Model}), marked 'our own tablet'.");
        var users = readme.Where(r => !r.With.Contains("our own tablet")).ToList();
        Assert.True(users.SequenceEqual(ByUsers),
            "README.md's table 'Tablets users have tested' is not the manual's list" + Where + ".\n  manual: "
            + string.Join("; ", ByUsers.Select(t => $"{t.Tablet} | {t.Model} | {t.With}")) + "\n  README: "
            + string.Join("; ", users.Select(t => $"{t.Tablet} | {t.Model} | {t.With}")));
    }

    [Fact]
    public void The_manuals_first_lines_name_every_tested_tablet()
    {
        var intro = Manual.Replace("\r", "").Split('\n').FirstOrDefault(l => l.StartsWith("Made and tested on"));
        Assert.True(intro != null, "The manual no longer has its 'Made and tested on ...' lines near the top.");
        NamesEveryModel(intro!, "The manual's 'Made and tested on ...' lines");
    }

    /// <summary>The family a tablet belongs to: its name without its size ("Intuos5 touch Medium" is an "Intuos5",
    /// "Intuos S Bluetooth" an "Intuos Bluetooth", "Intuos3 6x11" an "Intuos3", "Bamboo Fun Small (Pen &amp; Touch)" a
    /// "Bamboo Fun").</summary>
    internal static string Family(string tablet)
    {
        var name = Regex.Replace(tablet, @"\([^)]*\)", " ");
        var words = name.Split(' ', System.StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !Sizes.Contains(w) && !Regex.IsMatch(w, @"^\d+x\d+$") && !Regex.IsMatch(w, @"^\d+[A-Za-z]*$"));   // "Cintiq 22HD" is a "Cintiq"
        return string.Join(" ", words);
    }
    static readonly string[] Sizes = { "Small", "Medium", "Large", "XS", "S", "M", "L", "XL", "touch" };

    /// <summary>Names the family on its own, not only inside a longer family from the same list: "Intuos Pro" and
    /// "Intuos Bluetooth" do not name a plain "Intuos" (Grok Bot's review, 22 Dec 2026).</summary>
    static bool NamesFamilyAlone(string text, string family, IEnumerable<string> all)
    {
        foreach (var longer in all.Where(f => f.Length > family.Length && Names(f, family)).OrderByDescending(f => f.Length))
            text = Regex.Replace(text, @"(?<![A-Za-z0-9])" + Regex.Escape(longer) + @"(?![A-Za-z0-9])", " ");
        return Names(text, family);
    }

    static bool Names(string text, string family) => Regex.IsMatch(text, @"(?<![A-Za-z0-9])" + Regex.Escape(family) + @"(?![A-Za-z0-9])");

    /// <summary>The sentence a visitor reads first: the paragraph at the top of Home that says what the app was tested with.
    /// Digital Groceries' rule for it (26 Nov 2026): the family is enough there ("Intuos5"), no sizes; the sizes and model numbers
    /// are lower on the page for whoever wants to check their own tablet. So this sentence must name the family of every
    /// tablet in the list, and must not go back to naming sizes.</summary>
    [Fact]
    public void Homes_first_lines_name_the_family_of_every_tested_tablet()
    {
        var leads = Regex.Matches(Home, "<p class=\"lead\">(.*?)</p>", RegexOptions.Singleline)
            .Select(m => SiteHomePageTests.Visible(m.Groups[1].Value)).Where(t => t.Contains("Tested")).ToList();
        Assert.True(leads.Count == 1, $"Home should say what the app was tested with in exactly one of its first paragraphs (found {leads.Count}).");
        var lead = leads[0];
        Assert.True(Names(lead, "Wacom " + Family(Ours.Tablet)), $"Home's first lines do not name our own test tablet, the Wacom {Family(Ours.Tablet)}.");
        foreach (var t in ByUsers)
            Assert.True(Names(lead, Family(t.Tablet)),
                $"Home's first lines say what the app was tested with but do not name the {Family(t.Tablet)} (for the {t.Tablet}).{Where}\n  They say: {lead.Trim()}");
        var tested = lead[lead.IndexOf("Tested", System.StringComparison.Ordinal)..];
        var size = Regex.Match(tested, @"\b(Small|Medium|Large)\b");
        Assert.False(size.Success, $"Home's first lines name a size (\"{size.Value}\"); the family is enough there, the sizes are lower on the page.\n  They say: {tested.Trim()}");
    }

    [Fact]
    public void A_tablets_family_is_its_name_without_its_size()
    {
        Assert.Equal("Intuos3", Family("Intuos3 6x11"));
        Assert.Equal("Intuos4", Family("Intuos4 Medium"));
        Assert.Equal("Intuos5", Family("Intuos5 touch Large"));
        Assert.Equal("Intuos Pro", Family("Intuos Pro Medium (2013)"));
        Assert.Equal("Intuos Bluetooth", Family("Intuos S Bluetooth"));
        Assert.Equal("Bamboo Fun", Family("Bamboo Fun Small (Pen & Touch)"));
        Assert.True(Names("with the Intuos3, Intuos5 and Intuos Pro.", "Intuos5"));
        Assert.False(Names("with the Intuos3 and Intuos5.", "Intuos Bluetooth"));
        Assert.False(Names("with the Intuos3 and Intuos5.", "Intuos"));   // "Intuos3" does not name the plain Intuos
        Assert.Equal("Cintiq", Family("Cintiq 22HD"));
        Assert.Equal("Cintiq", Family("Cintiq 27QHD"));
        Assert.False(NamesFamilyAlone("Intuos Pro and Intuos Bluetooth", "Intuos", new[] { "Intuos", "Intuos Pro", "Intuos Bluetooth" }));
        Assert.True(NamesFamilyAlone("Intuos, Intuos Pro and Intuos Bluetooth", "Intuos", new[] { "Intuos", "Intuos Pro", "Intuos Bluetooth" }));
    }

    /// <summary>Lower on Home, after the install steps: our own test system on one of the short "chips", and under them the
    /// sentence with every tablet's model number (the long list is not a chip: on a phone it became a seven-line blob).</summary>
    [Fact]
    public void Home_gives_the_model_number_of_every_tested_tablet()
    {
        var facts = Regex.Match(Home, "<ul class=\"facts\">(.*?)</ul>\\s*<p class=\"muted\">(.*?)</p>", RegexOptions.Singleline);
        Assert.True(facts.Success, "Home no longer has its <ul class=\"facts\"> list with a <p class=\"muted\"> sentence under it.");
        // Digital Groceries, 11 Dec 2026: the Home chip stays "Made and tested on the latest macOS 27.2.1 Golden Gate" ("No. They stay
        // the way they are."), so Home no longer has to name our own test tablet; the users' tablets are still all named under the chips.
        NamesEveryModel(SiteHomePageTests.Visible(facts.Value), "Home's list (Free and open source ... All supported Wacom tablets) with the sentence under it", ours: false);
        foreach (var chip in Regex.Matches(facts.Groups[1].Value, "<li>(.*?)</li>", RegexOptions.Singleline).Select(m => SiteHomePageTests.Visible(m.Groups[1].Value).Trim()))
            Assert.True(chip.Length <= 70, $"Home's list is drawn as short rounded chips; this one is too long for a phone ({chip.Length} letters): {chip}");
        Assert.DoesNotContain("Tested only on that system and tablet", Home);   // the line that was true before users told us more
    }

    /// <summary>Digital Groceries, 22 Dec 2026: "Add a check if this button text needs update". The text the Tell a friend
    /// button on Home gives the user to send ("home.recommend.text") says which tablets users have tested the app with, by
    /// family ("Wacom Intuos3, Intuos4, ... and Bamboo Fun"). RecommendButtonTests checks it against a fixed list of
    /// families, so a tablet added to the manual's list would have been left out of it. It must name the family of our own tablet and of every tablet in the list, in every language
    /// (the family names are not translated).</summary>
    [Fact]
    public void Tell_a_friend_names_the_family_of_every_tested_tablet_in_every_language()
    {
        var dir = Path.Combine(Root(), "OpenTabletArtist", "Assets", "i18n");
        var files = Directory.GetFiles(dir, "*.json").OrderBy(f => f).ToList();
        Assert.True(files.Count >= 13, $"Expected the 13 language files in {dir}, found {files.Count}.");
        var families = new[] { Family(Ours.Tablet) }.Concat(ByUsers.Select(t => Family(t.Tablet))).Distinct().ToList();
        foreach (var f in files)
        {
            using var j = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f));
            Assert.True(j.RootElement.TryGetProperty("home.recommend.text", out var p), $"{Path.GetFileName(f)} has no home.recommend.text (the Tell a friend text).");
            // Only the sentence with the tested tablets counts: "Wacom's last Intuos driver" earlier on must not stand in for a
            // plain Intuos. It is the sentence that names the most families (sentence ends in every script: . 。 । ! ?).
            var text = Regex.Split(p.GetString()!, @"(?<=[.。।!?！？])\s+|\n+")
                .OrderByDescending(sentence => families.Count(fam => NamesFamilyAlone(sentence, fam, families))).First();
            foreach (var fam in families)
                Assert.True(NamesFamilyAlone(text, fam, families),
                    $"The Tell a friend text in {Path.GetFileName(f)} (home.recommend.text) does not name the {fam}, a tested tablet.{Where}\n  It says: {text}");
        }
    }

    [Fact]
    public void The_websites_llms_txt_names_every_tested_model()
        => NamesEveryModel(Read("site", "src", "llms.txt"), "site/src/llms.txt");

    [Fact]
    public void The_websites_Help_page_names_every_tested_model()
        => NamesEveryModel(SiteHomePageTests.Visible(Read("site", "src", "help", "index.html")), "The website's Help page (made from the manual)");
}
