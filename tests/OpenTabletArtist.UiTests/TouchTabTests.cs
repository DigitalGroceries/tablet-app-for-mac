using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using OtdInterop;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V36 item 22 (Digital Groceries 21 Dec 2026: "We need a new app tab for Touch settings similar to the mocktab app"; built from the owner's
/// own picture; "Should the Touch tab only appear for tablets that have touch?": "Yes"): the Touch tab, its switches reaching the driver, the
/// Touch area's corners, and nothing changing for a profile written before Version 36.</summary>
public class TouchTabTests
{
    static (Window W, TabletDetailView View, TabletDetailViewModel Vm, List<Settings> Applied) Open(string tablet)
    {
        var profile = new Profile { Tablet = tablet, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        var settings = new Settings { Profiles = new ProfileCollection { profile } };
        var applied = new List<Settings>();
        var vm = new TabletDetailViewModel(profile, settings,
            applyAction: s => { applied.Add(s); return Task.FromResult(SettingsApplyOutcome.Live); },
            refreshAction: () => Task.FromResult<(Settings?, Profile?)>((settings, profile)));
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1000 };
        w.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        return (w, view, vm, applied);
    }

    [AvaloniaFact]
    public void Only_a_tablet_with_touch_has_the_Touch_tab()
    {
        var (w, view, vm, _) = Open("Wacom PTK-440");
        try { Assert.False(view.FindControl<RadioButton>("TouchTab")!.IsVisible); }
        finally { w.Close(); vm.Dispose(); }
        (w, view, vm, _) = Open("Wacom PTH-651");
        try
        {
            var tab = view.FindControl<RadioButton>("TouchTab")!;
            Assert.True(tab.IsVisible);
            Assert.Equal("touch", tab.Content);
        }
        finally { w.Close(); vm.Dispose(); }
    }

    [AvaloniaFact]
    public void A_profile_from_before_Version_36_keeps_todays_touch()
    {
        var o = TouchTrackpad.ReadOptions(new Profile { Tablet = "Wacom PTH-651", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) });
        Assert.True(o.TapToClick); Assert.True(o.TwoFingerRightClick); Assert.True(o.TwoFingerScroll); Assert.False(o.ReverseScroll);
        Assert.Equal(500, o.PalmRejectionMs);
        Assert.True(o.WholeSurface);
    }

    [AvaloniaFact]
    public async Task The_switches_palm_rejection_and_area_reach_the_driver()
    {
        var (w, view, vm, applied) = Open("Wacom PTH-651");
        try
        {
            view.FindControl<RadioButton>("TouchTab")!.IsChecked = true;
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            Assert.True(view.FindControl<Control>("TouchTabContent")!.IsEffectivelyVisible);
            vm.TouchTapToClick = false;
            vm.TouchTwoFingerRightClick = false;
            vm.TouchReverseScroll = true;
            vm.TouchPalmRejectionMs = 1200;
            vm.TouchArea = new Rect(0.1, 0.2, 0.5, 0.6);
            await vm.FlushPendingEditsAsync();
            Dispatcher.UIThread.RunJobs();
            var profile = applied.Last().Profiles.First(p => p.Tablet == "Wacom PTH-651");
            var o = TouchTrackpad.ReadOptions(profile);
            Assert.False(o.TapToClick); Assert.False(o.TwoFingerRightClick); Assert.True(o.TwoFingerScroll); Assert.True(o.ReverseScroll);
            Assert.Equal(1200, o.PalmRejectionMs);
            Assert.Equal(0.1f, o.AreaLeft, 3); Assert.Equal(0.2f, o.AreaTop, 3); Assert.Equal(0.6f, o.AreaRight, 3); Assert.Equal(0.8f, o.AreaBottom, 3);
            Assert.Equal("1.2 s", vm.TouchPalmRejectionText.Replace(',', '.'));

            vm.TouchWholeSurfaceAreaCommand.Execute(null);
            Assert.True(vm.TouchWholeSurface);
        }
        finally { w.Close(); vm.Dispose(); }
    }

    [AvaloniaFact]
    public void Dragging_a_green_corner_changes_the_touch_area()
    {
        var (w, view, vm, _) = Open("Wacom PTH-651");
        try
        {
            view.FindControl<RadioButton>("TouchTab")!.IsChecked = true;
            for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            var ed = view.FindControl<OpenTabletArtist.Controls.TouchAreaEditor>("TouchAreaEditorControl")!;
            var corner = ed.TranslatePoint(ed.Corner(2), w)!.Value;               // bottom-right
            var s = ed.Surface();
            var target = ed.TranslatePoint(new Point(s.X + s.Width * 0.5, s.Y + s.Height * 0.5), w)!.Value;
            w.MouseDown(corner, MouseButton.Left); Dispatcher.UIThread.RunJobs();
            w.MouseMove(target); Dispatcher.UIThread.RunJobs();
            w.MouseUp(target, MouseButton.Left); Dispatcher.UIThread.RunJobs();
            Assert.InRange(vm.TouchArea.Right, 0.48, 0.52);
            Assert.InRange(vm.TouchArea.Bottom, 0.48, 0.52);
            Assert.Equal(0, vm.TouchArea.X, 3);
            Assert.False(vm.TouchWholeSurface);
        }
        finally { w.Close(); vm.Dispose(); }
    }

    /// <summary>The owner's picture, point 6: all Off/On switches line up in one column.</summary>
    [AvaloniaFact]
    public void All_touch_switches_line_up()
    {
        var (w, view, vm, _) = Open("Wacom PTH-651");
        try
        {
            view.FindControl<RadioButton>("TouchTab")!.IsChecked = true;
            for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            var xs = new[] { "TouchOnSwitch", "TouchTapToClickSwitch", "TouchRightClickSwitch", "TouchScrollSwitch", "TouchMomentumSwitch", "TouchReverseSwitch" }
                .Select(n => view.FindControl<ToggleSwitch>(n)!.TranslatePoint(new Point(0, 0), w)!.Value.X).ToList();
            Assert.True(xs.Max() - xs.Min() < 1, "switches at x " + string.Join(", ", xs.Select(x => x.ToString("0.0"))));
        }
        finally { w.Close(); vm.Dispose(); }
    }
}
