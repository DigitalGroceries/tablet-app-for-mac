using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V36 item 21 (Digital Groceries 21 Dec 2026: "Everything in the app should stay ankered on the left side of the app windows ... Expanding an
/// app window can show more of the app pages content but never rearrange the content." and "Everything should stay at the position where it is when
/// the app window is at its minimum size"): on Home, the Tablet page tabs and Settings, every button, tab, slider, box and word keeps its place and
/// size when the app window is made wider. Counted, so a page that drew nothing can't pass.</summary>
public class WindowAnchoredLeftTests
{
    static Dictionary<string, Rect> Places(double width, string page, string? tab)
    {
        using var mac = UiPlatform.PretendMac();
        Sweep.Hook();
        var mw = new MainWindow { Width = width, Height = 1100 };
        mw.Show();
        void Settle() { for (int i = 0; i < 12; i++) { Dispatcher.UIThread.RunJobs(); mw.UpdateLayout(); } }
        Settle();
        var vm = (MainViewModel)mw.DataContext!;
        if (page == "tablet")
        {
            var details = (System.Collections.IDictionary)typeof(MainViewModel)
                .GetField("_tabletDetails", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(vm)!;
            details[DigitalGroceriesTablet.Name] = DigitalGroceriesTablet.Page();
            vm.TabletPage.SetTablets(new[] { (DigitalGroceriesTablet.Name, true) });
            vm.CurrentPage = vm.TabletPage;
            Settle();
            if (tab != null) { mw.GetVisualDescendants().OfType<TabletDetailView>().First().FindControl<RadioButton>(tab)!.IsChecked = true; Settle(); }
        }
        else if (page == "settings") { vm.NavigateCommand.Execute(vm.Settings); Settle(); }
        var result = new Dictionary<string, Rect>();
        int n = 0;
        foreach (var c in mw.GetVisualDescendants().OfType<Control>()
                     .Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0 && c is Button or RadioButton or Slider or TextBox or ComboBox or ToggleSwitch or TextBlock))
        {
            var p = c.TranslatePoint(new Point(0, 0), mw);
            if (p is not { } pt || pt.Y > 1100) continue;
            var key = $"{c.GetType().Name}#{c.Name}#{(c as TextBlock)?.Text}#{n++}";
            result[key] = new Rect(pt, c.Bounds.Size);
        }
        mw.Close();
        return result;
    }

    [AvaloniaTheory]
    [InlineData("home", null)]
    [InlineData("tablet", "PenTab")]
    [InlineData("tablet", "KeyboardTab")]
    [InlineData("tablet", "MappingTab")]
    [InlineData("settings", null)]
    public void Nothing_moves_or_stretches_when_the_window_is_wider(string page, string? tab)
    {
        var narrow = Places(1040, page, tab);
        var wide = Places(1600, page, tab);
        Assert.True(narrow.Count >= 20, $"{page} {tab}: only {narrow.Count} parts were seen - was the page drawn?");
        // matched by order (the same page builds the same parts in the same order)
        var a = narrow.ToList(); var b = wide.ToList();
        Assert.Equal(a.Count, b.Count);
        var faults = new List<string>();
        for (int i = 0; i < a.Count; i++)
        {
            var (r, o) = (a[i].Value, b[i].Value);
            if (System.Math.Abs(r.X - o.X) > 0.5 || System.Math.Abs(r.Width - o.Width) > 0.5)
                faults.Add($"{a[i].Key}: {r} at 1040, {o} at 1600");
        }
        Assert.True(faults.Count == 0, $"{page} {tab}: {faults.Count} parts moved or stretched:\n" + string.Join("\n", faults.Take(25)));
    }
}
