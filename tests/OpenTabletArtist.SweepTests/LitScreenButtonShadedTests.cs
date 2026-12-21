using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V36 item 33 (Digital Groceries 21 Dec 2026: the Mapping page's lit screen buttons' "green fill does not follow the light
/// rule"): the lit number button is shaded from the top like every raised button, never one flat colour.</summary>
public class LitScreenButtonShadedTests
{
    [AvaloniaFact]
    public void LitScreenButton_IsShaded_NotFlat()
    {
        _ = new ThemeViewModel();
        var ed = DigitalGroceriesTablet.Page();
        var view = new TabletDetailView { DataContext = ed };
        var w = new Window { Content = view, Width = 1100, Height = 1000 }; w.Show();
        view.FindControl<RadioButton>("MappingTab")!.IsChecked = true;
        for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        ed.Displays = new System.Collections.Generic.List<OpenTabletArtist.Domain.DisplayInfo> { new(1, "Mac", 1728, 1117, 0, 0, true), new(2, "SONY", 3840, 2160, 1728, 0, false) };
        ed.SelectedDisplayNumber = 1;
        for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var lit = w.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("displayNumber") && b.Classes.Contains("lit")).ToList();
        var all = w.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("displayNumber"));
        Assert.True(lit.Count > 0, $"displayNumber={all} lit={lit.Count} rows={ed.DisplayRows.Count} sel={string.Join(',', ed.DisplayRows.Select(r => r.IsSelected))} area={ed.HasAreaMapping}");
        foreach (var b in lit)
        {
            var p = b.GetVisualDescendants().OfType<ContentPresenter>().First(c => c.Name == "PART_ContentPresenter");
            var fill = Assert.IsAssignableFrom<LinearGradientBrush>(p.Background);
            var top = fill.GradientStops.First().Color; var bottom = fill.GradientStops.Last().Color;
            Assert.True(top.G > bottom.G, "lighter at the top than at the bottom");
            Assert.IsAssignableFrom<LinearGradientBrush>(p.BorderBrush);
        }
        w.Close();
    }
}
