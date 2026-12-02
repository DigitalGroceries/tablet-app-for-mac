using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop.Profiles;
using Xunit;
using static OpenTabletArtist.SweepTests.Sweep;

namespace OpenTabletArtist.SweepTests;

/// <summary>V33 #278 (Digital Groceries, 2 Dec 2026, Version 33 test build 1: the Application row "does not show the applications icons and
/// instead shows the same generic image for all of them"): each tile shows the icon macOS gives for its application (MacAppIcon), and
/// keeps the drawn placeholder when there is none. macOS can't run here, so the icons are stand-ins drawn by the test.
/// Output: v33-app-icons.png (stand-in icons, not the real ones).</summary>
public class V33AppIconTests
{
    static string Dir => Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-33-shots";
    const string Ps = "com.adobe.Photoshop", Rhino = "com.mcneel.rhinoceros.8";

    static byte[] StandIn(Color c)
    {
        var bmp = new RenderTargetBitmap(new PixelSize(MacAppIcon.Pixels, MacAppIcon.Pixels));
        using (var ctx = bmp.CreateDrawingContext())
            ctx.DrawRectangle(new SolidColorBrush(c), null, new Rect(4, 4, 56, 56), 12, 12);
        using var ms = new MemoryStream();
        bmp.Save(ms);
        return ms.ToArray();
    }

    [AvaloniaFact]
    public async Task Each_application_tile_shows_its_own_icon_or_the_placeholder()
    {
        _ = new ThemeViewModel();
        var before = MacAppIcon.Source;
        MacAppIcon.ClearCacheForTests();
        MacAppIcon.Source = (id, _) => id == Ps ? StandIn(Color.Parse("#2E6FD8")) : null;   // Rhino: macOS gives nothing
        try
        {
            var ed = DigitalGroceriesTablet.Page();
            foreach (var id in new[] { Ps, Rhino }) PerAppBindingStore.Remove(DigitalGroceriesTablet.Name, id);
            PerAppBindingStore.Add(DigitalGroceriesTablet.Name, Ps, "Adobe Photoshop", "", ed.EditorAllBindings());
            PerAppBindingStore.Add(DigitalGroceriesTablet.Name, Rhino, "Rhino 8", "", ed.EditorAllBindings());
            ed.LoadAppProfiles();
            var ps = ed.AppProfiles.First(t => t.BundleId == Ps);
            var rhino = ed.AppProfiles.First(t => t.BundleId == Rhino);
            Assert.True(ps.HasIcon);
            Assert.Equal(MacAppIcon.Pixels, ps.Icon!.PixelSize.Width);
            Assert.False(rhino.HasIcon);

            var view = new TabletDetailView { DataContext = ed };
            var w = new Window { Content = view, Width = 1100, Height = 420 }; w.Show();
            view.FindControl<RadioButton>("ToolFunctionsButton")!.IsChecked = true;
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            var psTile = view.GetVisualDescendants().OfType<RadioButton>().First(r => r.Tag as string == Ps);
            var rhinoTile = view.GetVisualDescendants().OfType<RadioButton>().First(r => r.Tag as string == Rhino);
            Assert.True(psTile.GetVisualDescendants().OfType<Image>().Single(i => i.Name == "AppTileIcon").IsEffectivelyVisible);
            Assert.DoesNotContain(psTile.GetVisualDescendants().OfType<Viewbox>(), v => v.IsEffectivelyVisible);
            Assert.False(rhinoTile.GetVisualDescendants().OfType<Image>().Single(i => i.Name == "AppTileIcon").IsEffectivelyVisible);
            Assert.Contains(rhinoTile.GetVisualDescendants().OfType<Viewbox>(), v => v.IsEffectivelyVisible);
            Directory.CreateDirectory(Dir);
            w.CaptureRenderedFrame()!.Save($"{Dir}/v33-app-icons.png");
            w.Close();
        }
        finally
        {
            MacAppIcon.Source = before;
            MacAppIcon.ClearCacheForTests();
            foreach (var id in new[] { Ps, Rhino }) PerAppBindingStore.Remove(DigitalGroceriesTablet.Name, id);
        }
        await Task.CompletedTask;
    }
}
