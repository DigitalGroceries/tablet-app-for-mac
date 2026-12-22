using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V36 item 31 (Digital Groceries 21 Dec 2026: "Use the original thickness. The red outline should follow the highlight/shadow law";
/// 22 Dec "Much better"): the Record keys button's drawn 1 px edge is red on all four sides, lighter on the top and left than on the bottom
/// and right, in every look. (Before, the raised button's grey edge was drawn over the report's red outline, so it was never seen.)
/// The report's Record the problem uses the same Button.recordButton style (ReportRecordTests checks the class).</summary>
public class RecordButtonEdgeTests
{
    [AvaloniaFact]
    public void The_Record_keys_edge_is_red_and_lit_from_the_top_left_in_every_look()
    {
        using var mac = UiPlatform.PretendMac();
        Sweep.Hook();
        var faults = new List<string>(); int looks = 0;
        try
        {
            foreach (var (theme, step, look) in ButtonLookAuditTests.AuditLooks())
            {
                var tvm = V31ThemeShots.Choose(theme); tvm.PetalsEnabled = false; tvm.Lightness = step;
                var d = new BindingEditorDialog(new BindingEditorViewModel(AuxBinding.Unbound, "Pen button 1")) { Width = 900, Height = 640 };
                d.Show();
                for (int i = 0; i < 10; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); d.UpdateLayout(); }
                var b = d.GetVisualDescendants().OfType<Button>().First(x => x.Name == "RecordKeysButton");
                var cp = b.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
                using var frame = d.CaptureRenderedFrame()!;
                var px = Pixels(frame);
                var tl = cp.TranslatePoint(new Point(0, 0), d)!.Value;
                double scale = frame.PixelSize.Width / d.Bounds.Width;
                (int R, int G, int B) At(double x, double y)
                {
                    int ix = (int)Math.Floor((tl.X + x) * scale), iy = (int)Math.Floor((tl.Y + y) * scale);
                    int i = (iy * frame.PixelSize.Width + ix) * 4;
                    return (px[i], px[i + 1], px[i + 2]);   // RGBA
                }
                double w = cp.Bounds.Width, h = cp.Bounds.Height;
                var top = At(w / 2, 0.5); var left = At(0.5, h / 2); var bottom = At(w / 2, h - 0.5); var right = At(w - 0.5, h / 2);
                foreach (var (name, c) in new[] { ("top", top), ("left", left), ("bottom", bottom), ("right", right) })
                    if (!(c.R > c.G + 40 && c.R > c.B + 40)) faults.Add($"{look}: {name} edge not red {c}");
                if (top.R + top.G + top.B <= bottom.R + bottom.G + bottom.B) faults.Add($"{look}: top {top} not lighter than bottom {bottom}");
                if (left.R + left.G + left.B <= right.R + right.G + right.B) faults.Add($"{look}: left {left} not lighter than right {right}");
                if (cp.BorderThickness.Top != 1) faults.Add($"{look}: edge {cp.BorderThickness.Top} px, not 1");
                looks++;
                d.Close();
            }
        }
        finally { V31ThemeShots.Choose(ThemeService.Wacom).PetalsEnabled = true; LightnessService.Set(0); }
        Assert.True(looks >= 1);
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    static byte[] Pixels(Bitmap frame)
    {
        var size = frame.PixelSize;
        var buf = new byte[size.Width * size.Height * 4];
        var mem = System.Runtime.InteropServices.Marshal.AllocHGlobal(buf.Length);
        try { frame.CopyPixels(new PixelRect(size), mem, buf.Length, size.Width * 4); System.Runtime.InteropServices.Marshal.Copy(mem, buf, 0, buf.Length); }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(mem); }
        return buf;
    }
}
