using System.Linq;
using Avalonia.Headless.XUnit;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 (Digital Groceries 3 Dec 2026: the in-app manual explaining how to install the app is "like to find explanation on how
/// to open a box inside the box"): in the app the manual starts with using the app; the install sections stay in the file (PDF, website).</summary>
public class ManualInAppTests
{
    [AvaloniaFact]
    public void TheInstallSections_AreLeftOutInTheApp_AndKeptInTheFile()
    {
        var file = ManualWindow.Load("en");
        var app = ManualWindow.InApp(file);
        foreach (var section in ManualWindow.InstallSections)
        {
            Assert.Contains("## " + section + "\n", file);     // the PDF and the website keep them
            Assert.DoesNotContain("## " + section + "\n", app);
        }
        Assert.Contains("## Something doesn't work?", app);    // help stays
        Assert.Contains("## Home", app);
        Assert.Contains("## Updating", app);
        Assert.Contains("## Uninstalling", app);
        var lines = app.Split('\n');
        Assert.StartsWith("# Tablet App for Mac", lines[0]);
        Assert.Contains(lines, l => l.StartsWith("App version "));
        Assert.Contains(lines, l => l.StartsWith("Installing the app on another Mac?"));
        // the first section the reader meets is help or Home, not installing
        var firstSection = lines.First(l => l.StartsWith("## "));
        Assert.Equal("## Something doesn't work?", firstSection);
    }
}
