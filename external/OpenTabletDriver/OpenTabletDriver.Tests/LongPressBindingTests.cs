using System;
using System.Collections.Generic;
using OpenTabletDriver.Desktop.Binding;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Tablet;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>Tablet App for Mac #342b (Digital Groceries' mockup, 17 Dec 2026): a pen button's second action on a long press.</summary>
    public class LongPressBindingTests
    {
        private sealed class Recorder : IStateBinding
        {
            private readonly string _name;
            private readonly List<string> _log;
            public Recorder(string name, List<string> log) { _name = name; _log = log; }
            public void Press(TabletReference tablet, IDeviceReport report) => _log.Add(_name + " down");
            public void Release(TabletReference tablet, IDeviceReport report) => _log.Add(_name + " up");
        }

        private sealed class FakeTimer : IDisposable
        {
            public readonly Action Run; public readonly int Ms; public bool Cancelled;
            public FakeTimer(int ms, Action run) { Ms = ms; Run = run; }
            public void Dispose() => Cancelled = true;
            public void Fire() { if (!Cancelled) Run(); }
        }

        private readonly List<string> _log = new();
        private readonly List<FakeTimer> _timers = new();
        private readonly LongPressBinding _b;
        private static readonly IDeviceReport Report = new DeviceReport(new byte[1]);

        public LongPressBindingTests()
        {
            _b = new LongPressBinding(new Recorder("normal", _log), new Recorder("long", _log), () => _log.Add("flush"),
                (ms, run) => { var t = new FakeTimer(ms, run); _timers.Add(t); return t; });
        }

        [Fact]
        public void A_quick_press_does_the_normal_action_when_let_go()
        {
            _b.Press(null!, Report);
            Assert.Empty(_log);   // waits: it could still become a long press
            _b.Release(null!, Report);
            Assert.Equal(new[] { "normal down", "flush", "normal up" }, _log);
        }

        [Fact]
        public void A_held_press_does_the_long_action_and_not_the_normal_one()
        {
            _b.Press(null!, Report);
            _timers[0].Fire();
            Assert.Equal(new[] { "long down", "flush" }, _log);
            _b.Release(null!, Report);
            Assert.Equal(new[] { "long down", "flush", "long up" }, _log);
        }

        [Fact]
        public void The_timer_uses_the_hold_time()
        {
            _b.Press(null!, Report);
            Assert.Equal(LongPressBinding.DefaultHoldMs, _timers[0].Ms);
        }

        [Fact]
        public void Letting_go_cancels_the_timer()
        {
            _b.Press(null!, Report);
            _b.Release(null!, Report);
            Assert.True(_timers[0].Cancelled);
            _timers[0].Run();   // a late timer must do nothing
            Assert.Equal(new[] { "normal down", "flush", "normal up" }, _log);
        }

        [Fact]
        public void A_late_timer_from_an_earlier_press_is_ignored()
        {
            _b.Press(null!, Report);
            _b.Release(null!, Report);
            _b.Press(null!, Report);
            _timers[0].Run();
            Assert.Equal(new[] { "normal down", "flush", "normal up" }, _log);
            _b.Release(null!, Report);
            Assert.Equal(new[] { "normal down", "flush", "normal up", "normal down", "flush", "normal up" }, _log);
        }

        [Fact]
        public void A_second_press_while_down_is_ignored()
        {
            _b.Press(null!, Report);
            _b.Press(null!, Report);
            Assert.Single(_timers);
        }

        [Fact]
        public void Inside_a_double_press_a_quick_double_tap_gives_the_second_action()
        {
            long now = 0;
            var log = new List<string>();
            var timers = new List<FakeTimer>();
            var inner = new LongPressBinding(new Recorder("normal", log), new Recorder("long", log), null,
                (ms, run) => { var t = new FakeTimer(ms, run); timers.Add(t); return t; });
            var dbl = new DoublePressBinding(inner, new Recorder("double", log), () => now);
            now = 1000; dbl.Press(null!, Report);
            now = 1050; dbl.Release(null!, Report);
            now = 1150; dbl.Press(null!, Report);
            now = 1200; dbl.Release(null!, Report);
            Assert.Equal(new[] { "normal down", "normal up", "double down", "double up" }, log);
        }
    }
}
