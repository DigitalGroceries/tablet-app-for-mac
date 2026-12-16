using System;
using System.Diagnostics;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Tablet;

namespace OpenTabletDriver.Desktop.Binding
{
    /// <summary>
    /// Tablet App for Mac (Version 35, TASKS #342, jhalmos): a pen button with a second action on a double press.
    /// One press does the button's normal action at once, exactly as before (held actions keep working while held).
    /// A press that starts at most <see cref="WindowMs"/> after the release of a single press does the second action
    /// instead. Only a short tap (held at most <see cref="WindowMs"/>) can start a double press, so letting go of a held action
    /// (Scroll, a drag) and grabbing again quickly stays the normal action. A double press resets, so a third quick press is a
    /// normal one again.
    /// Not a plugin: the daemon wraps a pen button's binding in this when BindingSettings.PenButtonDoublePress has a
    /// store for that button.
    /// <para/>Modified for Tablet App for Mac: not part of OpenTabletDriver 0.6.8-rc1.
    /// </summary>
    public sealed class DoublePressBinding : IStateBinding
    {
        public const int DefaultWindowMs = 300;

        public DoublePressBinding(IStateBinding first, IStateBinding second, Func<long>? clockMs = null)
        {
            First = first;
            Second = second;
            _clockMs = clockMs ?? (() => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency);
        }

        public IStateBinding First { get; }
        public IStateBinding Second { get; }
        public int WindowMs { get; set; } = DefaultWindowMs;

        private readonly Func<long> _clockMs;
        private readonly object _gate = new object();
        private IStateBinding? _active;
        private long? _singleReleasedAt;
        private long _pressedAt;

        public void Press(TabletReference tablet, IDeviceReport report)
        {
            IStateBinding target;
            lock (_gate)
            {
                if (_active != null) return;   // already down
                long now = _clockMs();
                bool second = _singleReleasedAt is long at && now - at <= WindowMs;
                target = _active = second ? Second : First;
                _pressedAt = now;
                _singleReleasedAt = null;
            }
            target.Press(tablet, report);
        }

        public void Release(TabletReference tablet, IDeviceReport report)
        {
            IStateBinding? target;
            lock (_gate)
            {
                target = _active;
                if (target == null) return;
                _active = null;
                // Only a short single press (a tap) can start a double press.
                long now = _clockMs();
                _singleReleasedAt = ReferenceEquals(target, First) && now - _pressedAt <= WindowMs ? now : null;
            }
            target.Release(tablet, report);
        }

        public override string ToString() => $"{First} / double press: {Second}";
    }
}
