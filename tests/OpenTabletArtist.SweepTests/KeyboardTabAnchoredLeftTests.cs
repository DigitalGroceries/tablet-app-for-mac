using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V36 item 19 (Digital Groceries 21 Dec 2026, Tablet > Pen > Keyboard, narrow vs wide window: "The zone / space in red should never change
/// size when window is resized." and "NO app slider should change position or size with a window resizing !"; item 21: "Everything in the app
/// should stay ankered on the left side of the app windows"): on the Keyboard tab the keyboard picture, the two choices on the left and the
/// Keyboard size / Keyboard transparency sliders keep their places and sizes at the smallest window and at wide ones.</summary>
public class KeyboardTabAnchoredLeftTests
{
    static readonly string[] Parts = { "FloatingKeyboardBox", "FloatingKeyboardPicture", "KeyboardHoldBox", "KeyboardSlotBox",
        "KeyboardSizeSlider", "KeyboardSizeBox", "KeyboardTransparencySlider", "KeyboardTransparencyBox" };

    internal static Dictionary<string, Rect> Places(double width)
    {
        _ = new ThemeViewModel();
        var ed = DigitalGroceriesTablet.Page();
        var view = new TabletDetailView { DataContext = ed };
        var w = new Window { Content = view, Width = width, Height = 2000 }; w.Show();
        view.FindControl<RadioButton>("KeyboardTab")!.IsChecked = true;
        for (int i = 0; i < 12; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var result = new Dictionary<string, Rect>();
        foreach (var name in Parts)
        {
            var c = view.FindControl<Control>(name)!;
            Assert.True(c.IsEffectivelyVisible, $"{name} not shown at {width}");
            var p = c.TranslatePoint(new Point(0, 0), view)!.Value;
            result[name] = new Rect(p, c.Bounds.Size);
        }
        w.Close();
        return result;
    }

    [AvaloniaFact]
    public void Nothing_on_the_Keyboard_tab_moves_or_stretches_when_the_window_is_wider()
    {
        var narrow = Places(1040);
        var faults = new List<string>();
        foreach (var width in new[] { 1280.0, 1800.0 })
        {
            var wide = Places(width);
            foreach (var (name, r) in narrow)
            {
                var o = wide[name];
                if (System.Math.Abs(r.X - o.X) > 0.5 || System.Math.Abs(r.Y - o.Y) > 0.5 || System.Math.Abs(r.Width - o.Width) > 0.5)
                    faults.Add($"{name}: {r} at 1040, {o} at {width}");
            }
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>In the real app window at its smallest size (1040 wide) the whole Keyboard tab and the whole Mapping box show: nothing is cut off
    /// on the right (their fixed widths are the room they have there).</summary>
    [AvaloniaFact]
    public void The_whole_Keyboard_tab_shows_in_the_smallest_app_window()
    {
        using var mac = UiPlatform.PretendMac();
        Sweep.Hook();
        var mw = new MainWindow { Width = 1040, Height = 900 };
        mw.Show();
        try
        {
            for (int i = 0; i < 10; i++) { Dispatcher.UIThread.RunJobs(); mw.UpdateLayout(); }
            // The Tablet page inside the app window, as in ButtonLookAuditTests (a connected PTK-440 with factory settings).
            var vm = (MainViewModel)mw.DataContext!;
            var details = (System.Collections.IDictionary)typeof(MainViewModel)
                .GetField("_tabletDetails", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(vm)!;
            var ed = DigitalGroceriesTablet.Page();
            details[DigitalGroceriesTablet.Name] = ed;
            vm.TabletPage.SetTablets(new[] { (DigitalGroceriesTablet.Name, true) });
            vm.CurrentPage = vm.TabletPage;
            for (int i = 0; i < 20; i++) { Dispatcher.UIThread.RunJobs(); mw.UpdateLayout(); }
            var view = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(mw).OfType<TabletDetailView>().First();
            var faults = new List<string>();
            foreach (var (tab, part) in new[] { ("KeyboardTab", "KeyboardTabContent"), ("MappingTab", "MappingContent") })
            {
                view.FindControl<RadioButton>(tab)!.IsChecked = true;
                for (int i = 0; i < 10; i++) { Dispatcher.UIThread.RunJobs(); mw.UpdateLayout(); }
                var content = view.FindControl<Control>(part)!;
                var holder = content.Parent as Control;
                var right = content.TranslatePoint(new Point(content.Bounds.Width, 0), mw)!.Value.X;
                var room = holder is Decorator d ? holder.TranslatePoint(new Point(holder.Bounds.Width - d.Padding.Right - (holder is Border b ? b.BorderThickness.Right : 0), 0), mw)!.Value.X : mw.Bounds.Width;
                if (right > room + 0.5) faults.Add($"{part} ends at {right:0.#}, past the room it has ({room:0.#})");
                // and nothing inside it sticks out past its right edge (a fixed width that is too small cuts parts off)
                foreach (var c in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(content).OfType<Control>().Where(x => x.IsEffectivelyVisible && x.Bounds.Width > 0))
                {
                    var r = c.TranslatePoint(new Point(c.Bounds.Width, 0), mw)!.Value.X;
                    if (r > right + 0.5) faults.Add($"{part}: {c.GetType().Name} '{c.Name}' ends at {r:0.#}, past {right:0.#}");
                }
            }
            Assert.True(faults.Count == 0, string.Join("\n", faults));
        }
        finally { mw.Close(); }
    }
}
