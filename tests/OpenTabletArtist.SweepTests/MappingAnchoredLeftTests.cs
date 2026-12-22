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

/// <summary>Digital Groceries 22 Dec 2026 ("Rmember to anker all menus together so no window resizing can move them and separate them"; rule
/// item 21: everything anchored on the left): on the Mapping page the drawing, Rotation, the Size row, the figures table and the Chosen patch
/// column keep the same places relative to each other at the smallest window and at a wide one.</summary>
public class MappingAnchoredLeftTests
{
    static Dictionary<string, Rect> Places(double width)
    {
        _ = new ThemeViewModel();
        ScreenMasks.SetRaw("");
        var ed = DigitalGroceriesTablet.Page();
        var view = new TabletDetailView { DataContext = ed };
        var w = new Window { Content = view, Width = width, Height = 2000 }; w.Show();
        view.FindControl<RadioButton>("MappingTab")!.IsChecked = true;
        for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        ed.Displays = new List<OpenTabletArtist.Domain.DisplayInfo> { new(1, "Mac", 1728, 1117, 0, 0, true) };
        ed.SelectedDisplayNumber = 1;
        for (int i = 0; i < 12; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var origin = view.FindControl<Control>("MappingContent")!;
        var result = new Dictionary<string, Rect>();
        foreach (var name in new[] { "ActiveAreaDiagramControl", "MapRotationPanel", "MapSizeSlider", "MapFiguresTable", "PatchColumn", "RemovePatchButton", "PatchHeightBox" })
        {
            var c = view.FindControl<Control>(name)!;
            var p = c.TranslatePoint(new Point(0, 0), origin)!.Value;
            result[name] = new Rect(p, c.Bounds.Size);
        }
        w.Close();
        return result;
    }

    [AvaloniaFact]
    public void Nothing_on_the_Mapping_box_moves_apart_when_the_window_is_wider()
    {
        var narrow = Places(1040);
        var wide = Places(1600);
        foreach (var (name, r) in narrow)
        {
            var o = wide[name];
            Assert.True(System.Math.Abs(r.X - o.X) < 0.5 && System.Math.Abs(r.Y - o.Y) < 0.5 && System.Math.Abs(r.Width - o.Width) < 0.5,
                $"{name} moved or changed size: {r} at 1040, {o} at 1600");
        }
    }
}
