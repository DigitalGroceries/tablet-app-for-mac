using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Controls;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>
/// V36 item 67: the owner's five findings on test build 4 (24 Dec 2026). Each test here would have caught its finding: they click the
/// real controls and look at what the page shows, where the first tests only checked that the controls existed (the owner: "How are
/// you resting these things with entire menu missing?").
/// </summary>
public class PenPageTest4FindingsTests
{
    static int EditorOpened;   // how many times a menu's Edit… opened the action editor
    static bool EditorOfferedRadial;   // did the editor opened last offer the Radial menu and Colour palette tabs
    static AuxBinding? EditorAnswer;   // what the next editor "saves" (null = no change)

    static (TabletDetailViewModel Vm, TabletDetailView View, Window W) Open()
    {
        _ = new ThemeViewModel();
        var tablet = "Wacom Intuos4 PTK-440 f" + Guid.NewGuid().ToString("N")[..6];
        var profile = new Profile { Tablet = tablet, OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        profile.BindingSettings.TipButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Tip);
        profile.BindingSettings.EraserButton ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Eraser);
        profile.BindingSettings.PenButtons = new PluginSettingStoreCollection
            { PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.PenButton, 1), PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.PenButton, 2) };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: _ => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live),
            editBinding: (b, name) =>
            {
                EditorOpened++;
                EditorOfferedRadial = new BindingEditorViewModel(b, name).ShowRadialTab && new BindingEditorViewModel(b, name).ShowPaletteTab;
                return Task.FromResult<AuxBinding?>(EditorAnswer ?? b);
            });
        EditorAnswer = null;
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1150 }; w.Show();
        view.FindControl<RadioButton>("PenTab")?.SetCurrentValue(RadioButton.IsCheckedProperty, true);
        Settle(w);
        return (vm, view, w);
    }

    static void Settle(Window w) { for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }
    static T Named<T>(TabletDetailView v, string name) where T : Control => v.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    static void Click(Window w, Control c)
    {
        c.BringIntoView(); Settle(w);   // as a user scrolls to it (the page is taller than the test window)
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        Assert.True(new[] { w.InputHitTest(p) as Visual }.Concat((w.InputHitTest(p) as Visual)?.GetVisualAncestors() ?? Enumerable.Empty<Visual>()).Contains(c),
            $"{c.Name} is not what a click at its centre reaches (something covers it)");
        w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left); Settle(w);
    }

    // Found while testing the five: the page opened scrolled down (the Raw Pressure box took the focus), hiding the Feel buttons.
    [AvaloniaFact]
    public void The_Pen_page_opens_at_its_top_in_a_small_window()
    {
        var (_, view, w) = Open();
        var sv = Named<ScrollViewer>(view, "PenV2Scroll");
        Assert.True(sv.Extent.Height > sv.Viewport.Height, "the test window must be shorter than the page for this check");
        Assert.Equal(0, sv.Offset.Y);
        w.Close();
    }

    // V36 item 79: all four press boxes (Single, Double, Triple, Long) are visible at once with identical styling and no switch.
    [AvaloniaFact]
    public void The_four_press_boxes_are_all_visible_and_show_their_words_the_same_way()
    {
        var (vm, view, w) = Open();
        vm.SelectPenButton(1); Settle(w);
        TextBlock Words(string box) => Named<Border>(view, box).GetVisualDescendants().OfType<TextBlock>().Single();
        var single = Words("PenV2SingleBox");
        foreach (var name in new[] { "PenV2SingleBox", "PenV2OtherBoxDouble", "PenV2TripleBox", "PenV2OtherBox" })
        {
            var b = Named<Border>(view, name);
            Assert.True(b.IsVisible, $"{name} must be visible");
            var words = Words(name);
            Assert.Equal(single.Foreground?.ToString(), words.Foreground?.ToString());
            Assert.Equal(single.FontWeight, words.FontWeight);
            Assert.Equal(single.HorizontalAlignment, words.HorizontalAlignment);
            Assert.Equal(single.TextAlignment, words.TextAlignment);
        }
        Assert.Null(view.FindControl<ToggleSwitch>("PenV2PressSwitch"));
        w.Close();
    }

    // V36 item 80 (owner 25 Dec 2026): Eraser Feel and Tip Feel buttons lowered to align their text with Single press and Colour palette.
    [AvaloniaFact]
    public void Eraser_Feel_and_Tip_Feel_buttons_align_with_Single_press_and_Colour_palette()
    {
        var (_, view, w) = Open();
        double MidY(Control c) => c.TranslatePoint(new Point(0, 0), view)!.Value.Y + c.Bounds.Height / 2.0;
        var chips = Named<StackPanel>(view, "PenV2FeelChips");
        var wheelSwitch = Named<ToggleSwitch>(view, "PenV2WheelSwitch");
        var singleHeading = Named<StackPanel>(view, "PenV2Presses").GetVisualDescendants().OfType<TextBlock>().First();
        Assert.InRange(Math.Abs(MidY(chips) - MidY(wheelSwitch)), 0, 2.5);
        Assert.InRange(Math.Abs(MidY(chips) - MidY(singleHeading)), 0, 2.5);
        w.Close();
    }

    // 67a: "Pen and Eraser circles lost their ability to be clicked and highlighted were the click in the circle duplicates what the
    // Eraser feel and Tip feel buttons do + the preset options the ExpressKeys have."
    [AvaloniaFact]
    public void A_click_on_the_Eraser_circle_shows_the_erasers_settings_lights_the_circle_and_opens_its_presets()
    {
        var (vm, view, w) = Open();
        Assert.False(vm.EraserSettingsShown);
        PenActionMenu.LastOpened?.Hide();
        var before = PenActionMenu.LastOpened;
        Click(w, Named<Border>(view, "PenV2Eraser"));
        Assert.True(vm.EraserSettingsShown);
        Assert.Contains("selected", Named<Border>(view, "PenV2Eraser").Classes);
        Assert.DoesNotContain("selected", Named<Border>(view, "PenV2Tip").Classes);
        Assert.NotSame(before, PenActionMenu.LastOpened);
        Assert.Contains(PenActionMenu.ToggleName, PenActionMenu.LastOpened!.Items.OfType<MenuItem>().Select(i => i.Name));
        PenActionMenu.LastOpened.Hide(); w.Close();
    }

    // V36 item 69, the owner 24 Dec 2026: "This menu should not exist as the pen tip should do only 1 thing always. Its a pen after all so
    // it need to pen... Clicking the circle should highlight it and switch to Tip Feel button menu."
    [AvaloniaFact]
    public void A_click_on_the_Tip_circle_lights_it_and_shows_the_tips_settings_and_opens_no_menu()
    {
        var (vm, view, w) = Open();
        vm.EraserSettingsShown = true; Settle(w);
        PenActionMenu.LastOpened?.Hide();
        var before = PenActionMenu.LastOpened;
        Click(w, Named<Border>(view, "PenV2Tip"));
        Assert.True(vm.TipSettingsShown);
        Assert.False(vm.EraserSettingsShown);
        Assert.Contains("selected", Named<Border>(view, "PenV2Tip").Classes);
        Assert.DoesNotContain("selected", Named<Border>(view, "PenV2Eraser").Classes);
        Assert.True(Named<StackPanel>(view, "PenV2TipFeel").IsVisible);
        Assert.Same(before, PenActionMenu.LastOpened);   // no menu opened
        w.Close();
    }

    // 67b: "The Eraser Feel button is not showing the Eraser feel menu that should replace the Tip Feel menu when the Eraser Feel
    // button or the Eraser pen circle are clicked."
    [AvaloniaFact]
    public void The_Eraser_Feel_button_replaces_the_tips_settings_with_the_erasers_own()
    {
        var (vm, view, w) = Open();
        Assert.True(Named<StackPanel>(view, "PenV2TipFeel").IsEffectivelyVisible);
        Assert.False(Named<StackPanel>(view, "PenV2EraserFeel").IsEffectivelyVisible);

        Click(w, Named<RadioButton>(view, "PenV2EraserChip"));
        Assert.True(vm.EraserSettingsShown);
        var eraser = Named<StackPanel>(view, "PenV2EraserFeel");
        Assert.True(eraser.IsEffectivelyVisible);
        Assert.False(Named<StackPanel>(view, "PenV2TipFeel").IsEffectivelyVisible);
        Assert.Equal("Eraser Feel", eraser.GetVisualDescendants().OfType<TextBlock>().First().Text);
        // its slider is the eraser's own: moving it changes the eraser's feel and leaves the tip's alone
        double tip = vm.TipFeel;
        eraser.GetVisualDescendants().OfType<SliderLcdRow>().Single().Slider.Value = 0.6; Settle(w);
        Assert.Equal(0.6, vm.EraserFeel, 3);
        Assert.Equal(tip, vm.TipFeel, 6);
        // Manual Pressure is the eraser's, Double Click Fix (tip only) is hidden in its place, the curve box names the eraser
        Assert.True(Named<SliderLcdRow>(view, "PenV2ManualEraser").IsEffectivelyVisible);
        Assert.False(Named<SliderLcdRow>(view, "PenV2ManualTip").IsEffectivelyVisible);
        Assert.Equal(0, Named<Border>(view, "PenV2DoubleClick").Opacity);
        Assert.True(Named<TextBlock>(view, "PenV2AdvancedTitleEraser").IsEffectivelyVisible);

        Click(w, Named<RadioButton>(view, "PenV2TipChip"));
        Assert.True(Named<StackPanel>(view, "PenV2TipFeel").IsEffectivelyVisible);
        Assert.Equal(1, Named<Border>(view, "PenV2DoubleClick").Opacity);
        Assert.True(Named<TextBlock>(view, "PenV2AdvancedTitleTip").IsEffectivelyVisible);
        w.Close();
    }

    // V36 item 75 (the owner, 25 Dec 2026: "Switching between eraser and tip meny on the same app page resizes the bottom part of the menu / page.
    // This should not happen."): nothing on the page moves or changes size when the pen end is switched, at any window width.
    [AvaloniaTheory]
    [InlineData(1046)]
    [InlineData(1100)]
    [InlineData(1500)]
    public void Switching_between_Eraser_and_Tip_moves_and_resizes_nothing_on_the_page(int width)
    {
        var (vm, view, w) = Open();
        w.Width = width; Settle(w);
        string[] names = { "PenV2Root", "PenV2Left", "PenV2FeelBox", "PenV2DoubleClick", "PenV2PressureSwitch", "PenV2Movement", "PenV2RightSide", "PenV2Main", "PenV2Advanced", "PenV2Preview" };
        System.Collections.Generic.Dictionary<string, Rect> Measure() => names.ToDictionary(n => n, n =>
        {
            var c = Named<Control>(view, n);
            var at = c.TranslatePoint(new Point(0, 0), w)!.Value;
            return new Rect(Math.Round(at.X, 1), Math.Round(at.Y, 1), Math.Round(c.Bounds.Width, 1), Math.Round(c.Bounds.Height, 1));
        });
        Click(w, Named<RadioButton>(view, "PenV2TipChip"));
        var tip = Measure();
        Click(w, Named<RadioButton>(view, "PenV2EraserChip"));
        Assert.True(vm.EraserSettingsShown);
        var eraser = Measure();
        foreach (var n in names) Assert.True(tip[n] == eraser[n], $"{n} is {tip[n]} with Tip Feel and {eraser[n]} with Eraser Feel (window {width} wide)");
        Click(w, Named<RadioButton>(view, "PenV2TipChip"));
        var back = Measure();
        foreach (var n in names) Assert.True(tip[n] == back[n], $"{n} did not come back: {tip[n]} before, {back[n]} after (window {width} wide)");
        w.Close();
    }

    // 67c: "Colour palette and radial menu images are cropped."
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_wheel_and_its_ring_lie_whole_inside_their_button(bool radial)
    {
        var (vm, view, w) = Open();
        vm.PenWheelShowsRadial = radial; Settle(w);
        var button = Named<Button>(view, "PenV2WheelButton");
        var frame = new Rect(button.Bounds.Size).Inflate(0.5);
        foreach (var v in button.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0))
        {
            var tl = v.TranslatePoint(new Point(0, 0), button)!.Value;
            var r = new Rect(tl, v.Bounds.Size);
            Assert.True(frame.Contains(r), $"{v.GetType().Name} {v.Name} at {r} runs outside the button ({button.Bounds.Size}) and would be cut off");
        }
        // and nothing above it clips it either: every ancestor up to the page is at least as big where it sits
        var ring = Named<EmbossRing>(view, "PenV2WheelRing");
        var root = Named<Grid>(view, "PenV2Root");
        var ringRect = new Rect(ring.TranslatePoint(new Point(0, 0), root)!.Value, ring.Bounds.Size);
        foreach (var a in ring.GetVisualAncestors().OfType<Control>().TakeWhile(a => a != root).Where(a => a.ClipToBounds))
        {
            var ar = new Rect(a.TranslatePoint(new Point(0, 0), root)!.Value, a.Bounds.Size).Inflate(0.5);
            Assert.True(ar.Contains(ringRect), $"{a.GetType().Name} {a.Name} clips the wheel's ring ({ar} vs {ringRect})");
        }
        w.Close();
    }

    // 67d: "West shows North and West points at North in tilt rotation"; 67e: "South points East and East points South in tilt rotation".
    // The pen's lean in the tablet's own terms: tilt X > 0 = leaning right (East), tilt Y > 0 = leaning toward the user (South).
    [AvaloniaTheory]
    [InlineData(30, 0, 0)]      // East  -> 0°, the label on the right
    [InlineData(0, 30, 90)]     // South -> 90°, the label at the front
    [InlineData(-30, 0, 180)]   // West  -> 180°, the label on the left
    [InlineData(0, -30, 270)]   // North -> 270°, the label at the back
    public void The_Tilt_page_shows_and_points_the_way_the_pen_leans(double tiltX, double tiltY, double expected)
    {
        var (vm, _, w) = Open();
        TiltTabTests.Feed(vm, new PenSample(100, 100, 1000, 1000, 0.5, tiltX, tiltY, 0, true, RawPressure: 1000, HasTilt: true));
        Assert.Equal(expected, vm.LiveAzimuth, 3);
        Assert.Equal($"{expected:0}°", vm.LiveAzimuthText);
        // the drawing puts the pointer at (cos, sin) of that number: x right, y toward the user (PenTilt3D)
        double rad = vm.LiveAzimuth * Math.PI / 180;
        Assert.Equal(Math.Sign(tiltX), Math.Sign(Math.Round(Math.Cos(rad), 6)));
        Assert.Equal(Math.Sign(tiltY), Math.Sign(Math.Round(Math.Sin(rad), 6)));
        w.Close();
    }

    /// <summary>The owner 24 Dec 2026: "check if the barell rotation isnt wrong as well. Probably test with a virtual art pen script?" A virtual
    /// Art Pen's report, as the driver sends it, moves the Tilt page's Rotation number and the pen picture's pink dot. Before, the page never
    /// got the rotation (it stayed 0 with a real pen).</summary>
    [AvaloniaTheory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void A_virtual_art_pens_rotation_reaches_the_tilt_page(int degrees)
    {
        var raw = (degrees > 180 ? degrees - 360 : degrees) * 5;   // the pen's own units: 0.2 degrees, 0 = its front toward the top of the tablet
        var report = Newtonsoft.Json.Linq.JObject.Parse(
            "{\"Tablet\":{\"Properties\":{\"Specifications\":{\"Digitizer\":{\"MaxX\":31496,\"MaxY\":19685},\"Pen\":{\"MaxPressure\":2047,\"MinRotation\":-900,\"MaxRotation\":899}}}},"
            + "\"Data\":{\"Position\":{\"X\":1000,\"Y\":1000},\"Pressure\":500,\"Tilt\":{\"X\":10,\"Y\":5},\"Rotation\":" + raw + "}}");
        Assert.True(OpenTabletArtist.Domain.DeviceReportSample.TryParse(report, out var sample));
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: s => Task.FromResult(OtdInterop.SettingsApplyOutcome.Live),
            refreshAction: () => Task.FromResult<(OpenTabletDriver.Desktop.Settings?, Profile?)>((settings, profile)));
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1000 }; w.Show();
        try
        {
            view.FindControl<RadioButton>("TiltTab")!.IsChecked = true;
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            TiltTabTests.Feed(vm, sample);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal($"{degrees}°", view.FindControl<TextBox>("TiltRotationBox")!.Text);
            Assert.Equal(degrees, Math.Round(view.FindControl<OpenTabletArtist.Controls.PenTilt3D>("PenTilt3DControl")!.Rotation!.Value));
        }
        finally { w.Close(); vm.Dispose(); }
    }

    /// <summary>The pink dot shows the side of the barrel the pen's front faces: 0° away from the viewer (the top of the tablet), 90° to the
    /// right, 180° toward the viewer, 270° to the left, whichever way the pen leans. Before, the dot's zero followed the lean.</summary>
    [Theory]
    [InlineData(0, 60)]
    [InlineData(90, 60)]
    [InlineData(180, 45)]
    [InlineData(270, 70)]
    [InlineData(40, 90)]
    public void The_rotation_dot_sits_on_the_side_the_pens_front_faces(double lean, double altitude)
    {
        var d0 = OpenTabletArtist.Controls.PenTilt3D.RotationDotSide(lean, altitude, 0);
        var d90 = OpenTabletArtist.Controls.PenTilt3D.RotationDotSide(lean, altitude, 90);
        var d180 = OpenTabletArtist.Controls.PenTilt3D.RotationDotSide(lean, altitude, 180);
        var d270 = OpenTabletArtist.Controls.PenTilt3D.RotationDotSide(lean, altitude, 270);
        Assert.True(d0.Y < -0.4, $"0°: away from the viewer, got y {d0.Y:0.00}");
        Assert.True(d90.X > 0.4, $"90°: right, got x {d90.X:0.00}");
        Assert.True(d180.Y > 0.4, $"180°: toward the viewer, got y {d180.Y:0.00}");
        Assert.True(d270.X < -0.4, $"270°: left, got x {d270.X:0.00}");
    }

    // V36 item 68, the owner's test 24 Dec 2026: "Double press and Long press both have the menu to turn them on or off, but the single
    // press buttons menu the On and Off dont work and is greyd out."
    [AvaloniaFact]
    public async Task The_single_press_menu_turns_the_button_off_and_on_again()
    {
        var (vm, view, w) = Open();
        vm.SelectPenButton(1); Settle(w);
        var box = Named<Border>(view, "PenV2SingleBox");
        string Words() => box.GetVisualDescendants().OfType<TextBlock>().Single().Text!;
        var wordsOn = Words();
        MenuItem Toggle()
        {
            PenActionMenu.LastOpened?.Hide();
            var before = PenActionMenu.LastOpened;
            Click(w, box);
            Assert.True(!ReferenceEquals(before, PenActionMenu.LastOpened), "the click on the Single press box opened no menu");
            return PenActionMenu.LastOpened!.Items.OfType<MenuItem>().Single(i => i.Name == PenActionMenu.ToggleName);
        }
        async Task Press(MenuItem item)
        {
            item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            for (int i = 0; i < 20; i++) { await Task.Delay(20); Settle(w); }
            PenActionMenu.LastOpened?.Hide();
        }
        var profileButtons = () => ((OpenTabletDriver.Desktop.Profiles.Profile)typeof(TabletDetailViewModel)
            .GetField("_profile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(vm)!).BindingSettings.PenButtons;
        Assert.NotNull(profileButtons()[0]);

        var off = Toggle();
        Assert.True(off.IsEnabled, "Turn off is greyed out in the single press menu");
        Assert.Equal("Turn off", off.Header);
        await Press(off);
        Assert.Equal("OFF", Words());
        Assert.Null(profileButtons()[0]);          // the driver gets nothing for the button: the press does nothing
        Assert.NotNull(profileButtons()[1]);       // the other button is untouched

        await Task.Delay(700);   // a second click sooner than this counts as a double click, which opens nothing
        var on = Toggle();
        Assert.True(on.IsEnabled);
        Assert.Equal("Turn on", on.Header);
        await Press(on);
        Assert.Equal(wordsOn, Words());
        Assert.NotNull(profileButtons()[0]);       // its action is back
        w.Close();
    }

    // The owner's screenshot of test build 6 (24 Dec 2026 23:22): the Single press box reads "None" with its menu open
    // (Edit…, Clear greyed, Turn off), and "Nothing in that menu is clickable and active."
    [AvaloniaFact]
    public async Task With_no_action_the_single_press_menu_still_works()
    {
        var (vm, view, w) = Open();
        vm.SelectPenButton(1); Settle(w);
        var box = Named<Border>(view, "PenV2SingleBox");
        string Words() => box.GetVisualDescendants().OfType<TextBlock>().Single().Text!;
        async Task<MenuItem> Item(string name)
        {
            await Task.Delay(700);   // not a double click
            PenActionMenu.LastOpened?.Hide();
            var before = PenActionMenu.LastOpened;
            Click(w, box);
            Assert.True(!ReferenceEquals(before, PenActionMenu.LastOpened), "the click on the Single press box opened no menu");
            return PenActionMenu.LastOpened!.Items.OfType<MenuItem>().Single(i => i.Name == name);
        }
        async Task Press(MenuItem item)
        {
            Assert.True(item.IsEnabled, $"{item.Header} is greyed out");
            if (item.Command is { } c) c.Execute(item.CommandParameter);
            item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            for (int i = 0; i < 20; i++) { await Task.Delay(20); Settle(w); }
            PenActionMenu.LastOpened?.Hide();
        }
        await Press(await Item(PenActionMenu.ClearName));
        var none = Words();
        Assert.False((await Item(PenActionMenu.ClearName)).IsEnabled);   // nothing left to clear: greyed, as in the screenshot

        var opened = EditorOpened;
        await Press(await Item(PenActionMenu.EditName));
        Assert.True(EditorOpened > opened, "Edit… opened no editor");

        await Press(await Item(PenActionMenu.ToggleName));
        Assert.Equal("OFF", Words());
        var on = await Item(PenActionMenu.ToggleName);
        Assert.Equal("Turn on", on.Header);
        await Press(on);
        Assert.Equal(none, Words());
        w.Close();
    }

    // V36 item 70, the owner 24 Dec 2026 (test build 7): "Whatever you did worsened how the pen circles click responds. Turn it back the
    // way it was. Now I have to click 2 times on a circle in order to register. Mouse or a pen the same."
    [AvaloniaFact]
    public void Every_single_click_on_a_circle_registers_also_quick_ones_and_with_the_erasers_menu_open()
    {
        var (vm, view, w) = Open();
        var tip = Named<Border>(view, "PenV2Tip"); var eraser = Named<Border>(view, "PenV2Eraser");
        void Press(Control c)   // one press, no wait: quick clicks one after another, as a hand does
        {
            var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
            w.MouseDown(p, MouseButton.Left); Settle(w);
            var shownOnPress = (vm.TipSettingsShown, vm.EraserSettingsShown);
            w.MouseUp(p, MouseButton.Left); Settle(w);
            Assert.Equal(shownOnPress, (vm.TipSettingsShown, vm.EraserSettingsShown));
        }
        tip.BringIntoView(); Settle(w);
        for (int round = 0; round < 3; round++)
        {
            Press(eraser);
            Assert.True(vm.EraserSettingsShown, $"round {round}: the click on the Eraser circle did not register");
            Press(tip);   // the Eraser's menu is open at this moment
            Assert.True(vm.TipSettingsShown, $"round {round}: the click on the Tip circle did not register");
        }
        Press(eraser); Press(eraser);   // twice on the same circle, quickly: still the eraser, and nothing breaks
        Assert.True(vm.EraserSettingsShown);
        PenActionMenu.LastOpened?.Hide(); w.Close();
    }

    // V36 item 71, the owner 24 Dec 2026 (Pen button 1 · long press window): "Where are the Radial Menu and Color Palette options in that
    // window for Pen buttons?" / "They should be assignable to any pen button just like the floating keyboard".
    [AvaloniaTheory]
    [InlineData(true, true)]     // long press, radial menu
    [InlineData(true, false)]    // long press, colour palette
    [InlineData(false, true)]    // double press, radial menu
    [InlineData(false, false)]   // double press, colour palette
    public async Task Long_press_and_double_press_can_be_the_radial_menu_or_the_colour_palette(bool longPress, bool radial)
    {
        var (vm, view, w) = Open();
        vm.SelectPenButton(1); Settle(w);
        var row = vm.SelectedPenRow!;
        EditorAnswer = radial ? AuxBinding.RadialMenu(null) : AuxBinding.ColourPalette(null);
        EditorOfferedRadial = false;
        (longPress ? row.ChooseLongPressCommand : row.ChooseDoublePressCommand).Execute(null);
        for (int i = 0; i < 25; i++) { await Task.Delay(20); Settle(w); }
        Assert.True(EditorOfferedRadial, "the window did not offer the Radial menu and Colour palette tabs");

        var profile = (Profile)typeof(TabletDetailViewModel).GetField("_profile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(vm)!;
        var saved = longPress ? PenLongPress.Read(profile.BindingSettings, 0).Action : PenDoublePress.Read(profile.BindingSettings, 0);
        Assert.Equal(radial ? AuxKind.RadialMenu : AuxKind.ColourPalette, saved.Kind);
        Assert.True(longPress ? PenLongPress.Read(profile.BindingSettings, 0).On : PenDoublePress.IsOn(profile.BindingSettings, 0));
        // what every settings send does (OtaSettingsPolicy.Prepare): the menu's pen filter goes into the profile, or the pen would draw
        // through the open menu. Before item 71 a menu saved only on a double press got no filter.
        Assert.True(RadialMenuBinding.IsUsed(profile));
        RadialMenuBinding.SyncFilter(profile);
        Assert.Contains(profile.Filters.OfType<PluginSettingStore>(), f => f.Path == RadialMenuBinding.FilterTypeName && f.Enable);
        // and the box under the Long / Double press switch names it
        vm.SelectPenButton(1); Settle(w);
        var words = longPress ? vm.SelectedPenRow!.LongPressScreen : vm.SelectedPenRow!.DoublePressScreen;
        Assert.Contains(radial ? "Radial menu" : "Colour palette", words);
        w.Close();
    }

    // The same window's bottom line read "Floating keyboard + ?": the "?" is for a missing key, and the floating keyboard needs none.
    [AvaloniaFact]
    public void The_floating_keyboard_choice_shows_no_question_mark()
    {
        var editor = new BindingEditorViewModel(AuxBinding.OnScreenKeyboard, "Pen button 1 · long press");
        Assert.True(editor.OnScreenKeyboardChosen);
        var chips = editor.ComboParts.Where(p => p.IsChip).Select(p => p.Text).ToList();
        Assert.Single(chips);
        Assert.DoesNotContain("?", chips);
        editor.OnScreenKeyboardChosen = false; editor.Cmd = true;   // a modifier alone still asks for its key
        Assert.Contains("?", editor.ComboParts.Where(p => p.IsChip).Select(p => p.Text));
    }

    // V36 item 72, the owner's screenshot 24 Dec 2026 23:57 (pen button 1 = Radial menu, a four-line Single press box): "bug. the off lcd
    // screen is cut off". The tall box pushed the switch and the box under it down, under the Advanced box.
    [AvaloniaTheory]
    [InlineData(false)]   // the long Single press words
    [InlineData(true)]    // and the Long press box holding a radial menu too
    public async Task A_long_action_name_never_pushes_the_lower_press_box_out_of_sight(bool longPressToo)
    {
        var (vm, view, w) = Open();
        vm.SelectPenButton(1); Settle(w);
        double Top(Control c) => c.TranslatePoint(new Point(0, 0), view)!.Value.Y;
        double Bottom(Control c) => Top(c) + c.Bounds.Height;
        var dbl = Named<Border>(view, "PenV2OtherBoxDouble");
        var triple = Named<Border>(view, "PenV2TripleBox");
        var lower = Named<Border>(view, "PenV2OtherBox");
        var advanced = Named<Border>(view, "PenV2Advanced");
        double dblAt = Top(dbl), tripleAt = Top(triple), lowerAt = Top(lower);
        Assert.True(Bottom(lower) <= Top(advanced), "the test's starting layout is already cut");

        var row = vm.SelectedPenRow!;
        EditorAnswer = AuxBinding.RadialMenu(null);   // "Radial menu:" and every slice's name
        row.ChooseActionCommand.Execute(null);
        for (int i = 0; i < 25; i++) { await Task.Delay(20); Settle(w); }
        if (longPressToo)
        {
            EditorAnswer = AuxBinding.RadialMenu(null);
            vm.SelectedPenRow!.ChooseLongPressCommand.Execute(null);
            for (int i = 0; i < 25; i++) { await Task.Delay(20); Settle(w); }
        }
        vm.SelectPenButton(1); Settle(w);
        dbl = Named<Border>(view, "PenV2OtherBoxDouble");
        triple = Named<Border>(view, "PenV2TripleBox");
        lower = Named<Border>(view, "PenV2OtherBox");
        var single = Named<Border>(view, "PenV2SingleBox");
        Assert.Contains("Radial menu", single.GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.True(single.Bounds.Height > 60, "the Single press box should be tall here (several lines)");
        Assert.Equal(dblAt, Top(dbl), 0.6);       // fixed 127 px pitch keeps lower boxes stationary
        Assert.Equal(tripleAt, Top(triple), 0.6);
        Assert.Equal(lowerAt, Top(lower), 0.6);
        Assert.True(Bottom(single) < Top(dbl), "the Single press box reaches the Double press box");
        Assert.True(Bottom(lower) <= Top(advanced), $"the lower box (bottom {Bottom(lower):0}) is under the Advanced box (top {Top(advanced):0})");
        w.Close();
    }
}
