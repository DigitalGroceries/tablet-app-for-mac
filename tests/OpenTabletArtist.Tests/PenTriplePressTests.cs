using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using OpenTabletArtist.Domain;
using OpenTabletDriver.Desktop.Binding;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Tablet;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 79: pen button triple press (domain persistence + TriplePressBinding state machine).</summary>
public class PenTriplePressTests
{
    private static readonly AuxBinding Undo = new(AuxKind.Keyboard, new AuxCombo(false, false, false, "Z", true), AuxKeyBinding.None, AuxKeyBinding.None);
    private static readonly AuxBinding Redo = new(AuxKind.Keyboard, new AuxCombo(false, false, true, "Z", true), AuxKeyBinding.None, AuxKeyBinding.None);

    private static BindingSettings ThreeButtons() => new()
    {
        PenButtons = new PluginSettingStoreCollection { null!, null!, null! },
    };

    [Fact]
    public void Off_by_default_and_old_files_have_no_list()
    {
        var b = ThreeButtons();
        Assert.Null(b.PenButtonTriplePress);
        Assert.False(PenTriplePress.Read(b, 0).IsBound);
        Assert.False(PenTriplePress.IsOn(b, 0));
    }

    [Fact]
    public void Roundtrips_in_json_without_touching_pen_buttons()
    {
        var b = ThreeButtons();
        PenTriplePress.Write(b, 1, Undo, on: true);
        Assert.Equal(Undo.Combo, PenTriplePress.Read(b, 1).Combo);
        Assert.True(PenTriplePress.IsOn(b, 1));
        Assert.False(PenTriplePress.Read(b, 0).IsBound);
        Assert.Null(b.PenButtons[1]);

        var back = JsonConvert.DeserializeObject<BindingSettings>(JsonConvert.SerializeObject(b))!;
        Assert.Equal(Undo.Combo, PenTriplePress.Read(back, 1).Combo);
        Assert.True(PenTriplePress.IsOn(back, 1));
    }

    [Fact]
    public void Turning_the_last_one_off_removes_the_list()
    {
        var b = ThreeButtons();
        PenTriplePress.Write(b, 2, AuxBinding.OpenApp("/Applications/Safari.app"));
        PenTriplePress.Write(b, 2, AuxBinding.Unbound);
        Assert.Null(b.PenButtonTriplePress);
    }

    [Fact]
    public void Switch_Off_keeps_the_action()
    {
        var b = ThreeButtons();
        PenTriplePress.Write(b, 1, AuxBinding.OnScreenKeyboard, on: true);
        Assert.True(PenTriplePress.IsOn(b, 1));
        Assert.True(PenTriplePress.SetOn(b, 1, false));
        Assert.False(PenTriplePress.IsOn(b, 1));
        Assert.Equal(AuxKind.OnScreenKeyboard, PenTriplePress.Read(b, 1).Kind);
        Assert.False(PenTriplePress.SetOn(b, 0, true));
    }

    [Fact]
    public void Extra_pens_keep_their_triple_press()
    {
        var pen = ThreeButtons();
        PenTriplePress.Write(pen, 0, Redo, on: true);
        var target = ThreeButtons();
        PenBindings.Overlay(target, pen);
        Assert.Equal(Redo.Combo, PenTriplePress.Read(target, 0).Combo);
        Assert.True(PenTriplePress.IsOn(target, 0));
    }

    [Fact]
    public void Radial_menu_button_offers_triple_press_and_collects_filters()
    {
        var radial = AuxKeyBinding.MakeBinding(AuxBinding.RadialMenu(null));
        Assert.True(PenTriplePress.Offered(radial));
        var b = ThreeButtons();
        PenTriplePress.Write(b, 0, AuxBinding.RadialMenu(null), on: true);
        Assert.Contains(PenScrollBinding.AllBindings(b), s => s != null && RadialMenuBinding.Is(s));
    }

    private sealed class FakeBinding : IStateBinding
    {
        public readonly List<string> Events = new();
        private readonly string _name;
        public FakeBinding(string name) => _name = name;
        public void Press(TabletReference tablet, IDeviceReport report) => Events.Add(_name + "+");
        public void Release(TabletReference tablet, IDeviceReport report) => Events.Add(_name + "-");
    }

    private sealed class FakeTimer : IDisposable
    {
        public bool Cancelled { get; private set; }
        private readonly Action _run;
        public FakeTimer(Action run) => _run = run;
        public void Fire() { if (!Cancelled) _run(); }
        public void Dispose() => Cancelled = true;
    }

    [Fact]
    public void TriplePressBinding_single_double_and_triple_press_state_machine()
    {
        long now = 1000;
        var timers = new List<FakeTimer>();
        var events = new List<string>();
        var first = new FakeBinding("1");
        var second = new FakeBinding("2");
        var third = new FakeBinding("3");
        int flushes = 0;

        var b = new TriplePressBinding(first, second, third,
            flush: () => flushes++,
            clockMs: () => now,
            startTimer: (_, run) => { var t = new FakeTimer(run); timers.Add(t); return t; });

        // 1. Single press fires First immediately
        b.Press(null!, null!);
        Assert.Equal(new[] { "1+" }, first.Events);
        now += 50;
        b.Release(null!, null!);
        Assert.Equal(new[] { "1+", "1-" }, first.Events);

        // 2. Second short tap within WindowMs waits for timer, then fires Second on timeout
        now += 100;
        b.Press(null!, null!);
        Assert.Empty(second.Events);
        now += 50;
        b.Release(null!, null!);
        Assert.Empty(second.Events);
        Assert.True(timers.Count >= 2);
        timers[^1].Fire();
        Assert.Equal(new[] { "2+", "2-" }, second.Events);
        Assert.True(flushes >= 1);

        // 3. Three quick taps cancel pending Second and fire Third immediately
        first.Events.Clear(); second.Events.Clear(); third.Events.Clear(); timers.Clear();
        now += 500;
        b.Press(null!, null!); now += 40; b.Release(null!, null!); // tap 1
        now += 80;
        b.Press(null!, null!); now += 40; b.Release(null!, null!); // tap 2 (arms double timeout)
        var doubleTimer = timers[^1];
        now += 80;
        b.Press(null!, null!); // tap 3 cancels doubleTimer and fires Third!
        Assert.True(doubleTimer.Cancelled);
        Assert.Empty(second.Events);
        Assert.Equal(new[] { "3+" }, third.Events);
        now += 60;
        b.Release(null!, null!);
        Assert.Equal(new[] { "3+", "3-" }, third.Events);
    }

    [Fact]
    public void TriplePressBinding_with_no_double_press_still_fires_third_on_three_taps()
    {
        long now = 1000;
        var first = new FakeBinding("1");
        var third = new FakeBinding("3");
        var b = new TriplePressBinding(first, null, third, clockMs: () => now);

        b.Press(null!, null!); now += 40; b.Release(null!, null!);
        now += 80;
        b.Press(null!, null!); now += 40; b.Release(null!, null!);
        Assert.Empty(third.Events);
        now += 80;
        b.Press(null!, null!); now += 40; b.Release(null!, null!);
        Assert.Equal(new[] { "3+", "3-" }, third.Events);
    }

    [Fact]
    public void TriplePressBinding_held_second_press_fires_second_while_held()
    {
        long now = 1000;
        var timers = new List<FakeTimer>();
        var first = new FakeBinding("1");
        var second = new FakeBinding("2");
        var third = new FakeBinding("3");
        var b = new TriplePressBinding(first, second, third,
            clockMs: () => now,
            startTimer: (_, run) => { var t = new FakeTimer(run); timers.Add(t); return t; });

        b.Press(null!, null!); now += 40; b.Release(null!, null!);
        now += 80;
        b.Press(null!, null!); // hold second press
        timers[^1].Fire();     // hold timer expires -> Second pressed while held
        Assert.Equal(new[] { "2+" }, second.Events);
        now += 400;
        b.Release(null!, null!);
        Assert.Equal(new[] { "2+", "2-" }, second.Events);
        Assert.Empty(third.Events);
    }
}
