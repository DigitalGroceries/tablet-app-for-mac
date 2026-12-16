using System.Collections.Generic;
using OpenTabletDriver.Desktop.Binding;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Tablet;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>Tablet App for Mac #342 (jhalmos): a pen button's second action on a double press.</summary>
    public class DoublePressBindingTests
    {
        private sealed class Recorder : IStateBinding
        {
            private readonly string _name;
            private readonly List<string> _log;
            public Recorder(string name, List<string> log) { _name = name; _log = log; }
            public void Press(TabletReference tablet, IDeviceReport report) => _log.Add(_name + " down");
            public void Release(TabletReference tablet, IDeviceReport report) => _log.Add(_name + " up");
        }

        private long _now;
        private readonly List<string> _log = new();
        private readonly DoublePressBinding _b;
        private static readonly IDeviceReport Report = new DeviceReport(new byte[1]);

        public DoublePressBindingTests()
        {
            _b = new DoublePressBinding(new Recorder("normal", _log), new Recorder("second", _log), () => _now);
        }

        private void Tap(long at, long holdMs = 50)
        {
            _now = at; _b.Press(null!, Report);
            _now = at + holdMs; _b.Release(null!, Report);
        }

        [Fact]
        public void One_press_does_the_normal_action_at_once()
        {
            _now = 1000;
            _b.Press(null!, Report);
            Assert.Equal(new[] { "normal down" }, _log);   // no waiting for a second press
            _now = 1050;
            _b.Release(null!, Report);
            Assert.Equal(new[] { "normal down", "normal up" }, _log);
        }

        [Fact]
        public void A_quick_second_press_does_the_second_action_instead()
        {
            Tap(1000);
            Tap(1050 + 200);
            Assert.Equal(new[] { "normal down", "normal up", "second down", "second up" }, _log);
        }

        [Fact]
        public void A_second_press_exactly_at_the_limit_still_counts()
        {
            Tap(1000);
            Tap(1050 + DoublePressBinding.DefaultWindowMs);
            Assert.Equal("second down", _log[2]);
        }

        [Fact]
        public void A_slow_second_press_is_a_normal_press()
        {
            Tap(1000);
            Tap(1050 + DoublePressBinding.DefaultWindowMs + 1);
            Assert.Equal(new[] { "normal down", "normal up", "normal down", "normal up" }, _log);
        }

        [Fact]
        public void Letting_go_of_a_held_action_and_grabbing_again_stays_normal()
        {
            Tap(1000, holdMs: 2000);           // e.g. scrolling with the button held
            Tap(3000 + 100);                   // grab again quickly
            Assert.Equal(new[] { "normal down", "normal up", "normal down", "normal up" }, _log);
        }

        [Fact]
        public void A_third_quick_press_is_normal_again()
        {
            Tap(1000);
            Tap(1100);
            Tap(1200);
            Assert.Equal(new[] { "normal down", "normal up", "second down", "second up", "normal down", "normal up" }, _log);
        }

        [Fact]
        public void The_second_action_stays_down_while_held_and_is_released_once()
        {
            Tap(1000);
            _now = 1100; _b.Press(null!, Report);
            _now = 1110; _b.Press(null!, Report);   // repeated press reports while held change nothing
            _now = 3000; _b.Release(null!, Report);
            _b.Release(null!, Report);
            Assert.Equal(new[] { "normal down", "normal up", "second down", "second up" }, _log);
        }
    }
}
