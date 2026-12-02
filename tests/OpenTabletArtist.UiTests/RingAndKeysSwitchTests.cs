using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>TASKS #28 / #29: "All buttons" and the Touch Ring switch read "Off [switch] On", and the ring's label follows
/// the tablet in Wacom's words (Digital Groceries, 10 Nov 2026): "Touch Ring" for one ring (Intuos4 PTK-440), "Touch Rings" for two
/// (Cintiq 24HD), "Touch Strip" / "Touch Strips" for strip tablets. With two, each card has its own On/Off.</summary>
public class RingAndKeysSwitchTests
{
    private static WheelEditor Wheel(int i) => Wheel(i, strip: false);

    private static WheelEditor Wheel(int i, bool strip, bool showOnOff = false, bool canToggle = true, bool isOn = true)
    {
        ButtonBinding Row(string l) => new(0, AuxBinding.Unbound, isOtherBinding: false, otherLabel: "", canEdit: true, applyBinding: null, label: l);
        var ed = new RingModesEditor(i, RingModeBinding.Defaults, true, true, true, null, null, _ => Task.CompletedTask);
        return new WheelEditor(i, "Touch Ring " + (i + 1), true, Row("Clockwise"), Row("Anticlockwise"),
            new List<ButtonBinding> { Row("Centre button") }, 30, 30, 5, null, isStrip: strip, isOn: isOn,
            setOn: _ => Task.CompletedTask)
        { RingModes = ed, ShowOnOff = showOnOff, CanToggleOn = canToggle };
    }

    private static (TabletDetailViewModel, TabletDetailView, Window) Open(string tablet, int rings, string tab)
    {
        _ = new ThemeViewModel();
        var profile = TestPens.Arm(new Profile { Tablet = tablet, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) });
        profile.BindingSettings.AuxButtons = new PluginSettingStoreCollection();
        profile.BindingSettings.AuxButtons.Add(AuxKeyBinding.MakeKeyBinding("B")!);
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live));
        vm.PenButton1Row = new PenSwitchRowViewModel(PenSwitchKind.PenButton, 1, null, false, (_, _, _) => Task.CompletedTask);
        vm.PenButton2Row = new PenSwitchRowViewModel(PenSwitchKind.PenButton, 2, null, false, (_, _, _) => Task.CompletedTask);
        vm.Wheels = Enumerable.Range(0, rings).Select(Wheel).ToList();
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1100 }; w.Show();
        view.FindControl<RadioButton>(tab)!.IsChecked = true;
        for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        return (vm, view, w);
    }

    /// <summary>The row's children in order: label, "Off", the switch, "On".</summary>
    private static string[] Row(TabletDetailView view, string labelName)
    {
        var label = view.FindControl<TextBlock>(labelName)!;
        var panel = (StackPanel)label.Parent!;
        return panel.Children.Select(c => c switch { TextBlock t => t.Text ?? "", ToggleSwitch => "[switch]", _ => "?" }).ToArray();
    }

    [AvaloniaFact]
    public void OneRing_ShowsTouchRing_WithOffOnEitherSideOfTheSwitch()
    {
        var (vm, view, w) = Open("Wacom Intuos4 PTK-440", 1, "WheelsTab");
        Assert.Equal(new[] { "Touch Ring", "Off", "[switch]", "On" }, Row(view, "LblEnableWheels"));
        Assert.Equal("Turn Touch Ring Off to pause the ring. Your settings are kept.", view.FindControl<TextBlock>("LblRingAboutEnable")!.Text);
        w.Close();
    }

    [AvaloniaFact]
    public void TwoRings_ShowTouchRings_WithOffOnEitherSideOfTheSwitch()
    {
        var (vm, view, w) = Open("Wacom Cintiq 24HD", 2, "WheelsTab");
        Assert.Equal(new[] { "Touch Rings", "Off", "[switch]", "On" }, Row(view, "LblEnableWheels"));
        Assert.Equal("Turn Touch Rings Off to pause every ring, or use each ring's own On/Off. Your settings are kept.",
            view.FindControl<TextBlock>("LblRingAboutEnable")!.Text);
        // and no extra button next to the switch (Digital Groceries, 10 Nov: there is none)
        var panel = (StackPanel)view.FindControl<TextBlock>("LblEnableWheels")!.Parent!;
        Assert.Empty(panel.Children.Where(c => c is Button and not ToggleSwitch));
        w.Close();
    }

    [AvaloniaFact]
    public void TheLabel_FollowsTheNumberOfRings_WhenTheTabletChanges()
    {
        var (vm, view, w) = Open("Wacom Intuos4 PTK-440", 1, "WheelsTab");
        vm.Wheels = new[] { Wheel(0), Wheel(1) }.ToList();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Touch Rings", view.FindControl<TextBlock>("LblEnableWheels")!.Text);
        vm.Wheels = new[] { Wheel(0) }.ToList();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Touch Ring", view.FindControl<TextBlock>("LblEnableWheels")!.Text);
        w.Close();
    }

    [AvaloniaFact]
    public void StripTablets_SayTouchStrip_OrTouchStrips()
    {
        var (vm, view, w) = Open("Wacom Cintiq 22HD", 1, "WheelsTab");
        vm.Wheels = new[] { Wheel(0, strip: true) }.ToList();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new[] { "Touch Strip", "Off", "[switch]", "On" }, Row(view, "LblEnableWheels"));
        Assert.Equal("Turn Touch Strip Off to pause the strip. Your settings are kept.", view.FindControl<TextBlock>("LblRingAboutEnable")!.Text);
        vm.Wheels = new[] { Wheel(0, strip: true), Wheel(1, strip: true) }.ToList();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Touch Strips", view.FindControl<TextBlock>("LblEnableWheels")!.Text);
        Assert.DoesNotContain("wheel", vm.WheelEnableLabel, System.StringComparison.OrdinalIgnoreCase);
        w.Close();
    }

    /// <summary>The Off / switch / On row inside each ring card (its own On/Off).</summary>
    private static List<string[]> CardSwitchRows(TabletDetailView view) =>
        view.GetVisualDescendants().OfType<ToggleSwitch>()
            .Where(t => t.Name == "RingOwnSwitch" && ((Control)t.Parent!).IsVisible)
            .Select(t => ((StackPanel)t.Parent!).Children
                .Select(c => c switch { TextBlock tb => tb.Text ?? "", ToggleSwitch => "[switch]", _ => "?" }).ToArray())
            .ToList();

    [AvaloniaFact]
    public void TwoRings_EachCardHasItsOwnOffOnSwitch_GreyedWhileTheMainSwitchIsOff()
    {
        var (vm, view, w) = Open("Wacom Cintiq 24HD", 2, "WheelsTab");
        vm.Wheels = new[] { Wheel(0, false, showOnOff: true), Wheel(1, false, showOnOff: true, isOn: false) }.ToList();
        for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        // V33 #267: one card shows at a time (the switch above picks it), so each card's own switch is checked in turn
        var switches = new List<ToggleSwitch>();
        for (int card = 0; card < 2; card++)
        {
            for (int k = 0; k < 2; k++) vm.Wheels[k].IsShown = k == card;
            for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            var rows = CardSwitchRows(view).Where(r => r.Length > 0).ToList();
            Assert.Contains(new[] { "Off", "[switch]", "On" }, rows);
            switches.Add(view.GetVisualDescendants().OfType<ToggleSwitch>()
                .First(t => t.Name == "RingOwnSwitch" && t.DataContext == vm.Wheels[card]));
        }
        Assert.Equal(new bool?[] { true, false }, switches.Select(s => s.IsChecked).ToArray());
        Assert.All(switches, s => Assert.True(s.IsEnabled));

        // main switch Off: each card's switch is greyed and keeps its own state
        vm.Wheels = new[] { Wheel(0, false, showOnOff: true, canToggle: false), Wheel(1, false, showOnOff: true, canToggle: false, isOn: false) }.ToList();
        switches.Clear();
        for (int card = 0; card < 2; card++)
        {
            for (int k = 0; k < 2; k++) vm.Wheels[k].IsShown = k == card;
            for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            switches.Add(view.GetVisualDescendants().OfType<ToggleSwitch>()
                .First(t => t.Name == "RingOwnSwitch" && t.DataContext == vm.Wheels[card]));
        }
        Assert.All(switches, s => Assert.False(s.IsEnabled));
        Assert.Equal(new bool?[] { true, false }, switches.Select(s => s.IsChecked).ToArray());
        w.Close();
    }

    [AvaloniaFact]
    public void OneRing_HasNoSwitchOfItsOwn()
    {
        var (vm, view, w) = Open("Wacom Intuos4 PTK-440", 1, "WheelsTab");
        Assert.Empty(CardSwitchRows(view));
        w.Close();
    }

    [AvaloniaFact]
    public void ExpressKeys_AllButtons_HasOffOnEitherSideOfTheSwitch_AndAnOnOffItemOnEachKeyMenu()
    {
        var (vm, view, w) = Open("Wacom Intuos4 PTK-440", 1, "ButtonsTab");
        Assert.Equal(new[] { "All buttons", "Off", "[switch]", "On" }, Row(view, "LblEnableButtons"));
        Assert.True(vm.AuxButtons[0].ShowKeyToggle);
        var about = view.FindControl<Control>("AboutExpressKeys")!;
        var texts = about.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.DoesNotContain(texts, t => t != null && t.Contains("Enable buttons"));
        w.Close();
    }

    static string I18nDir()
    {
        var d = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !Directory.Exists(Path.Combine(d.FullName, "OpenTabletArtist", "Assets", "i18n"))) d = d.Parent;
        Assert.NotNull(d);
        return Path.Combine(d!.FullName, "OpenTabletArtist", "Assets", "i18n");
    }

    [Fact]
    public void EveryLocale_HasTheSwitchTexts_Translated()
    {
        string[] keys =
        {
            "tablet.expresskeys.enable", "tablet.switch.off", "tablet.switch.on", "tablet.expresskeys.key_turn_off",
            "tablet.expresskeys.key_turn_on", "tablet.expresskeys.key_needs_all", "tablet.expresskeys.enable_note",
            "tablet.expresskeys.key_note", "tablet.ring.enable", "tablet.ring.enable_all", "tablet.ring.about_enable",
            "tablet.ring.about_enable_all", "tablet.ring.needs_all", "tablet.ring.n",
            "tablet.strip.about_enable", "tablet.strip.about_enable_all", "tablet.strip.needs_all",
        };
        var dir = I18nDir();
        var files = Directory.GetFiles(dir, "*.json");
        // Version 29: Italian, Swedish and Brazilian Portuguese joined the 8 languages.
        Assert.Equal(OpenTabletArtist.Services.Localizer.Languages.Length - 1, files.Length);
        // Those three keep Wacom's own name "Touch Ring", as Wacom's manuals in those languages do.
        // V30 (TASKS #218): Hindi and Swahili keep it too; Wacom has no manuals in those languages, so the English product name stays.
        static bool KeepsWacomName(string file, string english) =>
            english.Contains("Touch Ring") && (file.EndsWith("it.json") || file.EndsWith("sv.json") || file.EndsWith("pt-BR.json")
                                               || file.EndsWith("hi.json") || file.EndsWith("sw.json"));
        var en = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(dir, "en.json")))!;
        foreach (var f in files)
        {
            var t = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f))!;
            foreach (var k in keys)
            {
                Assert.True(t.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v), $"{Path.GetFileName(f)} lacks {k}");
                if (!f.EndsWith("en.json") && !KeepsWacomName(f, en[k])) Assert.NotEqual(en[k], v);
                Assert.DoesNotContain("Enable buttons", v);
                Assert.DoesNotContain("Enable wheels", v);
            }
            if (f.EndsWith("es.json"))   // es.json says "tableta" and quotes labels with «»
                foreach (var k in keys) Assert.DoesNotMatch(@"\btablet\b", t[k]);
        }
    }
    /// <summary>V33 #267 (Digital Groceries, 2 Dec 2026: a switch between the two, each with its own settings; agreed: Dial 1 / Dial 2):
    /// with two wheels one card shows at a time, and the switch above picks it.</summary>
    [AvaloniaFact]
    public void TwoWheels_TheSwitchShowsOneCardAtATime()
    {
        var (vm, view, w) = Open("Wacom Cintiq 24HD", 2, "WheelsTab");
        var cards = view.GetVisualDescendants().OfType<OpenTabletArtist.Controls.Entity>()
            .Where(e => e.DataContext is WheelEditor).ToList();
        var buttons = view.FindControl<ItemsControl>("WheelSwitch")!.GetVisualDescendants().OfType<RadioButton>().ToList();
        Assert.True(view.FindControl<ItemsControl>("WheelSwitch")!.IsVisible);
        Assert.Equal(new[] { "Touch Ring 1", "Touch Ring 2" }, buttons.Select(b => b.Content?.ToString()).ToArray());
        Assert.Equal(new[] { true, false }, cards.Select(c => c.IsVisible).ToArray());
        Assert.Equal(new bool?[] { true, false }, buttons.Select(b => b.IsChecked).ToArray());

        buttons[1].IsChecked = true;                       // pick the second
        for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.Equal(new[] { false, true }, cards.Select(c => c.IsVisible).ToArray());
        Assert.False(vm.Wheels[0].IsShown);
        Assert.True(vm.Wheels[1].IsShown);
        w.Close();
    }

    [AvaloniaFact]
    public void OneWheel_HasNoSwitch()
    {
        var (_, view, w) = Open("Wacom Intuos4 PTK-440", 1, "WheelsTab");
        Assert.False(view.FindControl<ItemsControl>("WheelSwitch")!.IsVisible);
        w.Close();
    }
    /// <summary>V33 #267 / #273 (Digital Groceries, 2 Dec 2026): a dial is drawn as a dial (no ring, no centre button), a strip as a strip.</summary>
    [AvaloniaFact]
    public void A_dial_shows_the_dial_picture_and_a_strip_the_strip_picture()
    {
        var (vm, view, w) = Open("Wacom PTK-670", 1, "WheelsTab");
        var d = Wheel(0); var dial = new WheelEditor(0, "Dial", false, d.Clockwise, d.CounterClockwise, new List<ButtonBinding>(), 15, 15, 15, null)
            { RingModes = new RingModesEditor(0, RingModeBinding.Defaults, false, false, true, null, null, _ => Task.CompletedTask), IsDial = true };
        vm.Wheels = new[] { dial }.ToList();
        for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.Single(view.GetVisualDescendants().OfType<OpenTabletArtist.Controls.DialPicture>(), p => p.IsEffectivelyVisible);   // the plain panel's or the modes diagram's, one at a time
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Panel>(), p => p.Name == "PlainRingPicture" && p.IsEffectivelyVisible);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("ringCentre") && b.IsEffectivelyVisible);
        Assert.Equal("", dial.LiveReadout);
        dial.TurningClockwise = true;
        Assert.Equal("Clockwise", dial.LiveReadout);

        vm.Wheels = new[] { Wheel(0, strip: true) }.ToList();
        for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.Single(view.GetVisualDescendants().OfType<OpenTabletArtist.Controls.StripPicture>(), p => p.IsEffectivelyVisible);   // the plain panel's or the modes diagram's
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<OpenTabletArtist.Controls.DialPicture>(), x => x.IsEffectivelyVisible);
        w.Close();
    }
}

