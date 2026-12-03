using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V33 #286 (Digital Groceries 2 Dec 2026: "next to each ExpressKey can be added a custom label reminding the user what this
/// button do"): Logic Pro's keys with their own names, and the name box open on key 6.
/// Output: v33-key-names.png, v33-key-name-box.png.</summary>
public class V33KeyNameShots
{
    static string Dir => Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-33-shots";
    const string Logic = "com.apple.logic10";

    [AvaloniaFact]
    public async Task Logic_keys_with_their_own_names()
    {
        _ = new ThemeViewModel();
        var tablet = DigitalGroceriesTablet.Name;
        var names = KeyNameStore.ScopeOf(AuxKeyOffStore.ScopeKey(tablet, appBundleId: Logic));
        try
        {
            var ed = DigitalGroceriesTablet.Page();
            PerAppBindingStore.Remove(tablet, Logic);
            var b = PerAppBindingStore.CloneBindings(ed.EditorAllBindings());
            string[] keys = { "Space", "R", "Enter", "C", "K" };
            for (int i = 0; i < 5 && i < b.AuxButtons.Count; i++) b.AuxButtons[i] = AuxKeyBinding.MakeKeyBinding(keys[i])!;
            if (b.AuxButtons.Count > 5) b.AuxButtons[5] = AuxKeyBinding.MakeBinding(new AuxCombo(false, false, false, "Z", Cmd: true))!;
            PerAppBindingStore.Add(tablet, Logic, "Logic Pro", "", b);
            string[] label = { "Play / Stop", "Record", "Go to Beginning", "Cycle on/off", "Metronome on/off" };
            for (int i = 0; i < label.Length; i++) KeyNameStore.Set(names, i + 1, label[i]);
            ed.LoadAppProfiles();
            ed.SelectedAppBundleId = Logic;

            var view = new TabletDetailView { DataContext = ed };
            var w = new Window { Content = view, Width = 1100, Height = 1100 }; w.Show();
            view.FindControl<RadioButton>("ToolFunctionsButton")!.IsChecked = true;
            view.FindControl<RadioButton>("ButtonsTab")!.IsChecked = true;
            for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            Directory.CreateDirectory(Dir);
            w.CaptureRenderedFrame()!.Save($"{Dir}/v33-key-names.png");
            Assert.Equal("Play / Stop", ed.AuxButtons[0].CustomName);
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "KeyCardLabel" && t.Text == "Button 1" && t.IsEffectivelyVisible);

            var boxes = view.GetVisualDescendants().OfType<TextBox>().Where(t => t.Name == "KeyNameBox" && t.IsEffectivelyVisible).ToList();
            Assert.Equal(ed.AuxButtons.Count, boxes.Count);
            Assert.Equal("Play / Stop", boxes[0].Text);
            Assert.Equal("Custom label", boxes[5].Watermark);
            Assert.Single(boxes.Select(x => Math.Round(x.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value.X)).Distinct());   // the screens line up
            boxes[5].Focus();
            boxes[5].Text = "Undo";
            for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            w.CaptureRenderedFrame()!.Save($"{Dir}/v33-key-name-box.png");
            w.Close();
        }
        finally
        {
            PerAppBindingStore.Remove(tablet, Logic);
            AppSettings.Remove(names);
        }
        await Task.CompletedTask;
    }
}
