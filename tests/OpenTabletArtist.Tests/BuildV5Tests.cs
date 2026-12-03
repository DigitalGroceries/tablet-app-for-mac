using System.IO;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Version 5: no duplicate bottom About button; no personal names in the shipped manual.</summary>
public class BuildV5Tests
{
    static string Root()
    {
        var d = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "OpenTabletArtist.slnx"))) d = d.Parent;
        return d!.FullName;
    }

    [Fact]
    public void BottomBar_HasNoAboutButton()
    {
        var x = File.ReadAllText(Path.Combine(Root(), "OpenTabletArtist", "Views", "TabletDetailView.axaml"));
        Assert.DoesNotContain("OnBottomAbout", x);
        Assert.DoesNotContain("Content=\"About\" Click", x);
    }

    [Fact]
    public void Manual_HasNoPersonalName()
    {
        var m = File.ReadAllText(Path.Combine(Root(), "OpenTabletArtist", "Assets", "manual", "manual.md"));
        Assert.DoesNotContain("Z" + "ak", m);
        // The cover line names the version (V30 build 3, task list L6.7). Digital Groceries 3 Dec 2026: this test used to insist on
        // "App version 30", so the line was never moved on; the number is now checked where it is known, by the pack (step 9a).
        Assert.Matches(@"(?m)^App version \d+\. British English\.", m);
        Assert.Contains("PTH-650", m);           // L6.7: the tablets users told us work are named
        Assert.Contains("macOS 27.0.1", m);
    }
}
