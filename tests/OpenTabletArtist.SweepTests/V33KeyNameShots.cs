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
            // V33: About ExpressKeys beside the keys, as wide as the key list when there is room (Digital Groceries' window: about 1450 wide).
            w.Width = 1450;
            for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            w.CaptureRenderedFrame()!.Save($"{Dir}/v33-keys-about.png");
            w.Width = 1100;
            for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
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

            // V33 (Digital Groceries 2 Dec 2026: "completely remove the 3 dots and make the Button icons with the numbers inside and their
            // corresponding labels ... clickable so they open the same menu"): no "•••" on a key; its number chip and its name open the menu.
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<OpenTabletArtist.Controls.IconButton>(),
                b => (Avalonia.Automation.AutomationProperties.GetName(b) ?? "") == "More actions" && b.IsEffectivelyVisible);
            var nubs = view.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "KeyNubMenuButton" && b.IsEffectivelyVisible).ToList();
            var titles = view.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "KeyCardMenuButton" && b.IsEffectivelyVisible).ToList();
            Assert.Equal(ed.AuxButtons.Count, nubs.Count);
            var hint = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ExpressKeysFrameHint");
            Assert.True(hint.IsEffectivelyVisible);
            Assert.Equal("Click a button to choose what it does", hint.Text);
            Assert.Equal(ed.AuxButtons.Count, titles.Count);
            titles[1].Flyout!.ShowAt(titles[1]);
            for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            Assert.True(titles[1].Flyout!.IsOpen);
            w.CaptureRenderedFrame()!.Save($"{Dir}/v33-key-menu.png");
            titles[1].Flyout!.Hide();
            // V33 #287: the menu holds "Logic Pro actions"; picking "Fast Forward" sets key 3's shortcut and label.
            titles[2].Flyout!.ShowAt(titles[2]);
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            var menu3 = (MenuFlyout)titles[2].Flyout!;
            // V33 #293: "Search tool or action" comes first, then "Logic Pro actions".
            Assert.Equal("Search tool or action", Assert.IsType<MenuItem>(menu3.Items[0]).Header);
            var actions = Assert.IsType<MenuItem>(menu3.Items[1]);
            Assert.Equal("Logic Pro actions", actions.Header);
            actions.IsSubMenuOpen = true;
            var transport = actions.Items.OfType<MenuItem>().First(m => (string?)m.Header == "Transport");
            transport.IsSubMenuOpen = true;
            for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            w.CaptureRenderedFrame()!.Save($"{Dir}/v33-key-actions.png");
            var ff = transport.Items.OfType<MenuItem>().First(m => m.Tag is AppAction a && a.Name == "Fast Forward");
            ff.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); await Task.Delay(10); }
            Assert.Equal("Fast Forward", ed.AuxButtons[2].CustomName);
            var stored = AuxKeyBinding.ReadBinding(PerAppBindingStore.Find(tablet, Logic)!.Bindings.AuxButtons[2])!;
            Assert.Equal(new AuxCombo(false, true, false, "Period"), stored.Combo);   // what the driver gets: Shift + .
            menu3.Hide();
            nubs[2].Flyout!.ShowAt(nubs[2]);
            Dispatcher.UIThread.RunJobs();
            Assert.True(nubs[2].Flyout!.IsOpen);
            nubs[2].Flyout!.Hide();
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
