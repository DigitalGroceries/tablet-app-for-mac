using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>Digital Groceries 22 Dec 2026 ("I can enter the value but cant move the slider", "The value changes when I attempt to drag the slider
/// ... but the image does not change"): with a live tablet, the area is re-read every few hundred ms; a re-read while the Size handle was
/// held put the old size back under the pointer, so a drag never reached the area. Fails on the old code, passes with the fix.</summary>
public class MappingSizeSliderDragTests
{
    [AvaloniaFact]
    public void Dragging_the_Size_slider_resizes_the_area_even_when_the_tablet_is_re_read_mid_drag()
    {
        _ = new ThemeViewModel();
        var ed = DigitalGroceriesTablet.Page();
        var view = new TabletDetailView { DataContext = ed };
        var w = new Window { Content = view, Width = 1100, Height = 2000 }; w.Show();
        view.FindControl<RadioButton>("MappingTab")!.IsChecked = true;
        for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        ed.Displays = new System.Collections.Generic.List<OpenTabletArtist.Domain.DisplayInfo> { new(1, "Mac", 1728, 1117, 0, 0, true) };
        ed.SelectedDisplayNumber = 1;
        for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var log = new System.Text.StringBuilder();
        var slider = view.FindControl<Slider>("MapSizeSlider")!;
        var thumb = slider.GetVisualDescendants().OfType<Thumb>().First();
        var c = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), w)!.Value;
        log.AppendLine($"slider value {slider.Value} enabled {slider.IsEffectivelyEnabled} hitTestVisible {slider.IsHitTestVisible} thumb at {c}");
        var hit = w.InputHitTest(c) as Visual;
        log.AppendLine("hit: " + (hit == null ? "null" : string.Join(" < ", new[] { hit }.Concat(hit.GetVisualAncestors()).Take(8).Select(v => v.GetType().Name + (v is Control cc && !string.IsNullOrEmpty(cc.Name) ? "#" + cc.Name : "")))));
        var mid = slider.TranslatePoint(new Point(slider.Bounds.Width * 0.3, slider.Bounds.Height / 2), w)!.Value;
        var hit2 = w.InputHitTest(mid) as Visual;
        log.AppendLine("hit on track at 30%: " + (hit2 == null ? "null" : string.Join(" < ", new[] { hit2 }.Concat(hit2.GetVisualAncestors()).Take(8).Select(v => v.GetType().Name + (v is Control cc && !string.IsNullOrEmpty(cc.Name) ? "#" + cc.Name : "")))));
        w.MouseDown(c, MouseButton.Left); Dispatcher.UIThread.RunJobs();
        w.MouseMove(new Point(c.X - 100, c.Y)); Dispatcher.UIThread.RunJobs();
        // the live tablet's re-read arriving mid-drag with the OLD stored size (what happens on the real Mac)
        var t = ed.GetType().GetField("_profile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(ed) as OpenTabletDriver.Desktop.Profiles.Profile;
        typeof(TabletDetailViewModel).GetField("_sizeEditPending", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(ed, false);
        typeof(TabletDetailViewModel).GetMethod("UpdateActiveAreaSizePercent", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(ed, null);
        Dispatcher.UIThread.RunJobs();
        log.AppendLine($"mid-drag after a stale re-read: slider value {slider.Value} (stored area width {t?.AbsoluteModeSettings?.Tablet?.Width})");
        w.MouseUp(new Point(c.X - 100, c.Y), MouseButton.Left); Dispatcher.UIThread.RunJobs();
        log.AppendLine($"after drag 100 px left: slider value {slider.Value}, vm {ed.ActiveAreaSizePercent}");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 1500) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(20); }
        log.AppendLine($"1.5 s later: slider {slider.Value}, stored area width {t?.AbsoluteModeSettings?.Tablet?.Width}, diagram area {ed.TabletArea?.ToString()}");
        Assert.InRange(slider.Value, 45, 56);
        Assert.InRange(t!.AbsoluteModeSettings!.Tablet!.Width, 152.2 * 0.45, 152.2 * 0.56);
        w.Close();
    }

    /// <summary>V36 item 44a (Grok Bot reproduced it 22 Dec 2026): a click on the Size slider's track (not the handle) moved the value, and the
    /// next re-read from the tablet put the old size back while the button was still held. The size now stays where the track was clicked.</summary>
    [AvaloniaFact]
    public void Clicking_and_dragging_on_the_track_keeps_the_new_size_when_the_tablet_is_re_read()
    {
        _ = new ThemeViewModel();
        var ed = DigitalGroceriesTablet.Page();
        var view = new TabletDetailView { DataContext = ed };
        var w = new Window { Content = view, Width = 1100, Height = 2000 }; w.Show();
        view.FindControl<RadioButton>("MappingTab")!.IsChecked = true;
        for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        ed.Displays = new System.Collections.Generic.List<OpenTabletArtist.Domain.DisplayInfo> { new(1, "Mac", 1728, 1117, 0, 0, true) };
        ed.SelectedDisplayNumber = 1;
        for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var slider = view.FindControl<Slider>("MapSizeSlider")!;
        var thumb = slider.GetVisualDescendants().OfType<Thumb>().First();
        var thumbLeft = thumb.TranslatePoint(new Point(0, 0), w)!.Value.X;
        var p = slider.TranslatePoint(new Point(slider.Bounds.Width * 0.35, slider.Bounds.Height / 2), w)!.Value;
        Assert.True(p.X < thumbLeft, "the click must land on the track, left of the handle");
        var t = ed.GetType().GetField("_profile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(ed) as OpenTabletDriver.Desktop.Profiles.Profile;
        w.MouseDown(p, MouseButton.Left); Dispatcher.UIThread.RunJobs();
        var clicked = slider.Value;
        Assert.True(clicked < 99, $"a click on the track did not move the slider ({clicked})");
        // the live tablet's re-read arriving while the button is still held, with the OLD stored size
        typeof(TabletDetailViewModel).GetField("_sizeEditPending", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(ed, false);
        typeof(TabletDetailViewModel).GetMethod("UpdateActiveAreaSizePercent", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(ed, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(clicked, slider.Value);
        w.MouseMove(new Point(p.X - 20, p.Y)); Dispatcher.UIThread.RunJobs();
        w.MouseUp(new Point(p.X - 20, p.Y), MouseButton.Left); Dispatcher.UIThread.RunJobs();
        var after = slider.Value;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 1500) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(20); }
        Assert.True(slider.Value < 99, $"the size snapped back to {slider.Value} (was {after} on release)");
        Assert.InRange(t!.AbsoluteModeSettings!.Tablet!.Width, 1, 152.2 * 0.99);
        w.Close();
    }
}
