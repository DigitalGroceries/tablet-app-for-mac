using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V36 item 32 (Digital Groceries 21 Dec 2026: "All switches in the app should look the same"; the extra gap before "On" marked WRONG): on the
/// Tablet pages, the drawn slot (Border#OuterBorder) of every shown switch has its "Off" and "On" words the same distance away (within 2 pt).
/// Counted, so a page that drew no switches can't pass (Grok Bot's review).</summary>
public class SwitchGapTests
{
    [AvaloniaFact]
    public void Off_and_On_sit_the_same_distance_from_every_switch()
    {
        _ = new ThemeViewModel();
        var ed = DigitalGroceriesTablet.Page();
        var view = new TabletDetailView { DataContext = ed };
        var w = new Window { Content = view, Width = 1300, Height = 1400 }; w.Show();
        var faults = new List<string>(); int measured = 0;
        foreach (var tab in new[] { "PenTab", "WheelsTab", "ButtonsTab", "MappingTab" })
        {
            if (view.FindControl<RadioButton>(tab) is { } rb) rb.IsChecked = true;
            for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            foreach (var ts in w.GetVisualDescendants().OfType<ToggleSwitch>().Where(t => t.IsEffectivelyVisible))
            {
                var slot = ts.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "OuterBorder");
                if (slot == null || ts.Parent is not Panel row) continue;
                var words = row.Children.OfType<TextBlock>().Where(t => t.IsVisible).ToList();
                var s0 = slot.TranslatePoint(new Point(0, 0), w)!.Value; var s1 = slot.TranslatePoint(new Point(slot.Bounds.Width, 0), w)!.Value;
                var left = words.Where(t => t.TranslatePoint(new Point(0, 0), w)!.Value.X < s0.X).ToList();
                var right = words.Where(t => t.TranslatePoint(new Point(0, 0), w)!.Value.X > s1.X).ToList();
                if (left.Count == 0 || right.Count == 0) continue;
                var l = left.Last(); var r = right.First();
                double gl = s0.X - (l.TranslatePoint(new Point(0, 0), w)!.Value.X + l.Bounds.Width);
                double gr = r.TranslatePoint(new Point(0, 0), w)!.Value.X - s1.X;
                measured++;
                if (System.Math.Abs(gl - gr) > 2) faults.Add($"{tab} {ts.Name}: gap before slot {gl:0.0}, after {gr:0.0}");
            }
        }
        w.Close();
        Assert.True(measured >= 3, $"only {measured} switches with Off/On words were measured");
        Assert.True(faults.Count == 0, string.Join("\n", faults.Distinct()));
    }
}
