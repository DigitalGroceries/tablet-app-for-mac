using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Controls;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>
/// The owner, 24 Dec 2026: "You ALWAYS create GUI elements that are the same one by one instead of copying 1 and multiplying it in all
/// the spaces it is found thus insuring that they are all exactly the same. This should be a GUI rule for you." (GUI style guide 1b,
/// TEAM-RULES 7.12). On every Tablet page tab: sliders with a number box, number boxes, Off/On switches and pen press boxes that stand
/// in one column (same left edge) must be the same size, so a copy that was built by hand and drifted fails here.
/// </summary>
public class SameElementsSameSizeTests
{
    static (TabletDetailView View, Window W) Open()
    {
        _ = new ThemeViewModel();
        var tablet = "Wacom Intuos4 PTK-440 s" + Guid.NewGuid().ToString("N")[..6];
        var profile = new Profile { Tablet = tablet, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.TipButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Tip);
        profile.BindingSettings.EraserButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Eraser);
        profile.BindingSettings.PenButtons = new PluginSettingStoreCollection
            { PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.PenButton, 1), PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.PenButton, 2) };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live),
            editBinding: (b, _) => Task.FromResult<AuxBinding?>(b));
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1150 }; w.Show();
        Settle(w);
        vm.SelectPenButton(1); Settle(w);
        return (view, w);
    }

    static void Settle(Window w) { for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }

    /// <summary>Same-kind elements on the page: (kind, left edge, width) in page coordinates.</summary>
    internal static List<(string Kind, double Left, double Width, string What)> Elements(Control page, Visual root)
    {
        var list = new List<(string, double, double, string)>();
        void Add(string kind, Control c)
        {
            if (!c.IsEffectivelyVisible || c.Bounds.Width <= 0) return;
            if (c.TranslatePoint(new Point(0, 0), root) is not { } p) return;
            list.Add((kind, Math.Round(p.X), Math.Round(c.Bounds.Width), c.Name ?? c.GetType().Name));
        }
        foreach (var r in page.GetVisualDescendants().OfType<SliderLcdRow>()) { Add("slider of a slider row", r.Slider); Add("number box of a slider row", r.Box); }
        foreach (var t in page.GetVisualDescendants().OfType<ToggleSwitch>()) Add("Off/On switch", t);
        foreach (var b in page.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("penEndValue") && b.Width > 100)) Add("press box", b);
        return list;
    }

    /// <summary>Elements of one kind that start at the same left edge (one column) must have one width.</summary>
    internal static List<string> Mismatches(IEnumerable<(string Kind, double Left, double Width, string What)> els) =>
        els.GroupBy(e => (e.Kind, e.Left))
           .Where(g => g.Select(e => e.Width).Distinct().Count() > 1)
           .Select(g => $"{g.Key.Kind} at x {g.Key.Left}: widths {string.Join(", ", g.Select(e => $"{e.What} {e.Width}"))}")
           .ToList();

    [AvaloniaTheory]
    [InlineData("PenTab")]
    [InlineData("KeyboardTab")]
    [InlineData("MappingTab")]
    [InlineData("TiltTab")]
    public void Same_kind_elements_in_one_column_have_one_size(string tab)
    {
        var (view, w) = Open();
        view.FindControl<RadioButton>(tab)?.SetCurrentValue(RadioButton.IsCheckedProperty, true);
        Settle(w);
        var bad = Mismatches(Elements(view, view));
        Assert.True(bad.Count == 0, $"{tab}: same elements of different sizes:\n" + string.Join("\n", bad));
        w.Close();
    }

    [Fact]
    public void The_check_catches_a_copy_built_by_hand()
    {
        var els = new[] { ("slider of a slider row", 13.0, 132.0, "a"), ("slider of a slider row", 13.0, 126.0, "b"), ("Off/On switch", 300.0, 40.0, "c") };
        Assert.Single(Mismatches(els));
    }
}
