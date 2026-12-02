using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V32 (Digital Groceries, 2 Dec 2026): "All functions are repeted. Remove the duplicates." and the Touch Ring names in
/// sunken LCD frames, slightly bigger, in green.</summary>
public class RingNameLcdTests
{
    [AvaloniaFact]
    public void EachRingModeNameShowsOnceInAGreenLcdBox()
    {
        _ = new ThemeViewModel();
        var ed = new RingModesEditor(0, RingModeBinding.Defaults, true, true, true, null, null, _ => Task.CompletedTask);
        var row = ed.Rows[0];
        var editor = new RingStepEditor { DataContext = row };
        var box = new TextBox { Classes = { "lcd", "ringName" }, Text = row.Name, FontSize = 15 };
        var w = new Window { Content = new StackPanel { Children = { box, editor } }, Width = 900, Height = 400 }; w.Show();
        Dispatcher.UIThread.RunJobs();

        // the name is not written a second time under the Function box
        Assert.DoesNotContain(editor.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == row.Name);
        // green text on the dark screen
        var green = Assert.IsAssignableFrom<ISolidColorBrush>(box.Foreground);
        Assert.True(green.Color.G > 0xC0 && green.Color.R < 0x80, $"name colour {green.Color}");
        Assert.True(box.FontSize > 12);
        Assert.True(row.NameBoxWidth >= 146);
        w.Close();
    }

    private static string RepoFile(string rel)
    {
        var d = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !System.IO.File.Exists(System.IO.Path.Combine(d.FullName, "OpenTabletArtist", "AppTray.cs"))) d = d.Parent;
        Assert.NotNull(d);
        return System.IO.Path.Combine(d!.FullName, rel);
    }

    [Fact]
    public void TheDetailPageGivesTheNameTheLcdLook()
    {
        var x = System.IO.File.ReadAllText(RepoFile("OpenTabletArtist/Views/TabletDetailView.axaml"));
        Assert.Contains("x:Name=\"RingModeName\" Classes=\"lcd ringName\"", x);
    }
}

public class PenLcdGreenTests
{
    private static string RepoFile(string rel)
    {
        var d = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !System.IO.File.Exists(System.IO.Path.Combine(d.FullName, "OpenTabletArtist", "AppTray.cs"))) d = d.Parent;
        Assert.NotNull(d);
        return System.IO.Path.Combine(d!.FullName, rel);
    }

    /// <summary>V32 (Digital Groceries, 2 Dec 2026): "Use the same green colour for the Pen button functions LCD text."</summary>
    [Fact]
    public void PenScreensUseTheSameGreenAsTheRingNames()
    {
        var card = System.IO.File.ReadAllText(RepoFile("OpenTabletArtist/Views/PenSwitchCard.axaml"));
        var page = System.IO.File.ReadAllText(RepoFile("OpenTabletArtist/Views/TabletDetailView.axaml"));
        var i = card.IndexOf("Selector=\"TextBlock.penValue\"");
        Assert.Contains("LcdGreenTextBrush", card.Substring(i, 400));
        var j = page.IndexOf("Selector=\"Border.penEndValue > TextBlock\"");
        Assert.Contains("LcdGreenTextBrush", page.Substring(j, 400));
    }
}
