using System;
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

/// <summary>The owner, 24 Dec 2026: "Make sure all menus in the app are ankered to each other and window resizing does not pull them apart.
/// Resizing of window can show more or less of the app not changing how the app looks." ("y"). Every page (Home, every leaf page, every
/// Settings and Advanced tab) and every Tablet tab, at the smallest window, a wider one and a taller one: every button, tab, slider, box,
/// switch and word keeps its place and size relative to the page. The bottom bar is measured from the window's bottom edge (it stays
/// docked there, as the window's own frame). Counted, so a page that drew nothing can't pass.</summary>
public class AllPagesAnchoredTests
{
    const double W = 1040, H = 1100, Wide = 1600, Tall = 1700;

    public static IEnumerable<object[]> Pages()
    {
        foreach (var t in new[] { "PenTab", "KeyboardTab", "MappingTab", "TiltTab", "TouchTab" }) yield return new object[] { "tablet:Pen:" + t };
        yield return new object[] { "tablet:Functions:ButtonsTab" };
        foreach (var t in new[] { "AboutTab", "HoverTab" }) yield return new object[] { "tablet:More:" + t };
        foreach (var p in new[] { "home", "scribble", "settings-presets", "settings-hotkeys", "settings-theme", "settings-system", "advanced-daemon", "advanced-console", "advanced-customtabletconfigs", "advanced-plugins",
                     "settings-developer", "settings-troubleshooting" })
            yield return new object[] { p };
    }

    static Dictionary<string, Rect> Places(double width, double height, string page)
    {
        using var mac = UiPlatform.PretendMac();
        Sweep.Hook();
        var mw = new MainWindow { Width = width, Height = height };
        mw.Show();
        void Settle() { for (int i = 0; i < 14; i++) { Dispatcher.UIThread.RunJobs(); mw.UpdateLayout(); } }
        Settle();
        var vm = (MainViewModel)mw.DataContext!;
        if (page.StartsWith("tablet:"))
        {
            var parts = page.Split(':');
            var details = (System.Collections.IDictionary)typeof(MainViewModel)
                .GetField("_tabletDetails", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(vm)!;
            details[DigitalGroceriesTablet.Name] = DigitalGroceriesTablet.Page();
            vm.TabletPage.SetTablets(new[] { (DigitalGroceriesTablet.Name, true) });
            vm.CurrentPage = vm.TabletPage;
            Settle();
            var view = mw.GetVisualDescendants().OfType<TabletDetailView>().First();
            view.FindControl<RadioButton>("Tool" + parts[1] + "Button")!.IsChecked = true; Settle();
            view.FindControl<RadioButton>(parts[2])!.IsChecked = true; Settle();
        }
        else
        {
            var target = vm.ScreenshotTargets().FirstOrDefault(t => t.Slug == page);
            Assert.False(target.Navigate == null, $"no page '{page}' (pages: {string.Join(", ", vm.ScreenshotTargets().Select(t => t.Slug))})");
            target.Navigate(); Settle();
        }
        foreach (var c in mw.GetVisualAncestors().OfType<Control>()) c.IsEnabled = true;
        Settle();
        var footer = mw.GetVisualDescendants().OfType<SettingsFooterView>().FirstOrDefault();
        var result = new Dictionary<string, Rect>();
        int n = 0; var seen = new Dictionary<string, int>();
        foreach (var c in mw.GetVisualDescendants().OfType<Control>()
                     .Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0 && c is Button or RadioButton or Slider or TextBox or ComboBox or ToggleSwitch or TextBlock))
        {
            if (c.TranslatePoint(new Point(0, 0), mw) is not { } pt || pt.Y > H - 60 && !(footer != null && c.GetVisualAncestors().Contains(footer))) continue;
            if (c.GetVisualAncestors().OfType<Avalonia.Controls.Primitives.ScrollBar>().Any()) continue;   // a scroll bar grows with the window by design
            bool inFooter = footer != null && c.GetVisualAncestors().Contains(footer);
            var baseKey = $"{(inFooter ? "footer/" : "")}{c.GetType().Name}#{c.Name}#{(c as TextBlock)?.Text}";
            seen[baseKey] = seen.TryGetValue(baseKey, out var k) ? k + 1 : 1;
            var key = $"{baseKey}#{seen[baseKey]}"; n++;
            // the bottom bar is docked to the window's bottom edge: measure it from there
            result[key] = new Rect(new Point(pt.X, inFooter ? pt.Y - mw.ClientSize.Height : pt.Y), c.Bounds.Size);
        }
        mw.Close();
        return result;
    }

    static List<string> Compare(Dictionary<string, Rect> a, Dictionary<string, Rect> b, string label)
    {
        var faults = new List<string>();
        foreach (var (key, r) in a)
        {
            if (!b.TryGetValue(key, out var o)) { faults.Add($"{label} {key}: gone in the bigger window"); continue; }
            if (Math.Abs(r.X - o.X) > 0.5 || Math.Abs(r.Y - o.Y) > 0.5 || Math.Abs(r.Width - o.Width) > 0.5 || Math.Abs(r.Height - o.Height) > 0.5)
                faults.Add($"{label} {key}: {r} -> {o}");
        }
        return faults;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Pages))]
    public void A_bigger_window_shows_more_but_moves_nothing(string page)
    {
        var small = Places(W, H, page);
        Assert.True(small.Count >= 15, $"{page}: only {small.Count} parts were seen - was the page drawn?");
        var faults = Compare(small, Places(Wide, H, page), "wider");
        faults.AddRange(Compare(small, Places(W, Tall, page), "taller"));
        Assert.True(faults.Count == 0, $"{page}: {faults.Count} parts moved or stretched:\n" + string.Join("\n", faults.Take(30)));
    }
}
