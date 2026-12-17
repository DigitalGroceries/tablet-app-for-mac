using System;
using System.Threading;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Tablet;

namespace OpenTabletDriver.Desktop.Binding
{
    /// <summary>
    /// Tablet App for Mac (Version 35, TASKS #342b, Digital Groceries' own mockup of 17 Dec 2026): a pen button with a second
    /// action on a long press. A press that is let go within <see cref="HoldMs"/> does the button's normal action (pressed
    /// and let go at that moment). A press held for <see cref="HoldMs"/> does the long-press action instead: it is pressed
    /// when the time is up and let go when the button is let go, and the normal action is not done at all.
    /// The normal action waits for the release, so it can't be held down (a drag) while the long press is on; with the long
    /// press off the button is not wrapped and works exactly as before.
    /// Not a plugin: the daemon wraps a pen button's binding in this when BindingSettings.PenButtonLongPress has a store for
    /// that button.
    /// <para/>Modified for Tablet App for Mac: not part of OpenTabletDriver 0.6.8-rc1.
    /// </summary>
    public sealed class LongPressBinding : IStateBinding
    {
        public const int DefaultHoldMs = 500;

        /// <param name="normal">The button's own action (a quick press).</param>
        /// <param name="longPress">The action for a press held for <see cref="HoldMs"/>.</param>
        /// <param name="flush">Posts the pointer's pending state, so a mouse button's down and up in one report are not
        /// merged away (the Mac pointer posts a button only when its state differs at Flush).</param>
        /// <param name="startTimer">Starts a one-shot timer (tests replace it); returns a handle that cancels it.</param>
        public LongPressBinding(IStateBinding normal, IStateBinding longPress, Action? flush = null,
            Func<int, Action, IDisposable>? startTimer = null)
        {
            Normal = normal;
            LongPress = longPress;
            _flush = flush;
            _startTimer = startTimer ?? StartThreadingTimer;
        }

        public IStateBinding Normal { get; }
        public IStateBinding LongPress { get; }
        public int HoldMs { get; set; } = DefaultHoldMs;

        private readonly Action? _flush;
        private readonly Func<int, Action, IDisposable> _startTimer;
        private readonly object _gate = new object();
        private IDisposable? _timer;
        private bool _down, _held;
        private long _press;
        private TabletReference? _tablet;
        private IDeviceReport? _report;

        public void Press(TabletReference tablet, IDeviceReport report)
        {
            lock (_gate)
            {
                if (_down) return;
                _down = true;
                _held = false;
                _tablet = tablet;
                _report = report;
                long press = ++_press;
                _timer?.Dispose();
                _timer = _startTimer(Math.Clamp(HoldMs, 150, 3000), () => OnHeld(press));
            }
        }

        public void Release(TabletReference tablet, IDeviceReport report)
        {
            bool held;
            lock (_gate)
            {
                if (!_down) return;
                _down = false;
                _timer?.Dispose();
                _timer = null;
                held = _held;
                _held = false;
            }
            if (held)
            {
                LongPress.Release(tablet, report);
                return;
            }
            // A quick press: the normal action, pressed and let go now.
            Normal.Press(tablet, report);
            _flush?.Invoke();
            Normal.Release(tablet, report);
        }

        private void OnHeld(long press)
        {
            TabletReference? tablet;
            IDeviceReport? report;
            lock (_gate)
            {
                if (!_down || _held || press != _press) return;
                _held = true;
                tablet = _tablet;
                report = _report;
            }
            try
            {
                LongPress.Press(tablet!, report!);
                _flush?.Invoke();
            }
            catch (Exception e)
            {
                Log.Write(nameof(LongPressBinding), $"Long press action failed: {e.Message}", LogLevel.Warning);
            }
        }

        private static IDisposable StartThreadingTimer(int ms, Action run) =>
            new Timer(_ => run(), null, ms, Timeout.Infinite);

        public override string ToString() => $"{Normal} / long press: {LongPress}";
    }
}
