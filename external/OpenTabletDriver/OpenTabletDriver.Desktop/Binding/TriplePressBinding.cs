using System;
using System.Diagnostics;
using System.Threading;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Tablet;

namespace OpenTabletDriver.Desktop.Binding
{
    /// <summary>
    /// Tablet App for Mac (Version 36, item 79): a pen button with a triple-press action (and optionally a double-press action).
    /// Press 1 does the normal action at once (held actions and long press keep working as before).
    /// When a short tap 1 is followed within <see cref="WindowMs"/> by press 2, the double-press action waits up to
    /// <see cref="WindowMs"/> for a possible third press (or fires right away if press 2 is held past <see cref="WindowMs"/>).
    /// A third press within <see cref="WindowMs"/> of release 2 cancels the pending double press and runs <see cref="Third"/>
    /// immediately (supporting held actions while held).
    /// When no triple press is set on a button, the daemon keeps <see cref="DoublePressBinding"/> so double press has no wait.
    /// <para/>Modified for Tablet App for Mac: not part of OpenTabletDriver 0.6.8-rc1.
    /// </summary>
    public sealed class TriplePressBinding : IStateBinding
    {
        public const int DefaultWindowMs = DoublePressBinding.DefaultWindowMs;

        public TriplePressBinding(IStateBinding first, IStateBinding? second, IStateBinding third,
            Action? flush = null, Func<long>? clockMs = null, Func<int, Action, IDisposable>? startTimer = null)
        {
            First = first;
            Second = second;
            Third = third;
            _flush = flush;
            _clockMs = clockMs ?? (() => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency);
            _startTimer = startTimer ?? StartThreadingTimer;
        }

        public IStateBinding First { get; }
        public IStateBinding? Second { get; }
        public IStateBinding Third { get; }
        public int WindowMs { get; set; } = DefaultWindowMs;

        private readonly Action? _flush;
        private readonly Func<long> _clockMs;
        private readonly Func<int, Action, IDisposable> _startTimer;
        private readonly object _gate = new object();
        private IDisposable? _timer;
        private int _activeKind; // 0 = up, 1 = first, 2 = second (pending/held), 3 = third
        private bool _secondHeld;
        private int _tapCount;   // 0, 1 (after short tap 1), 2 (after short tap 2)
        private long? _lastReleaseAt;
        private long _pressedAt;
        private long _gen;
        private TabletReference? _tablet;
        private IDeviceReport? _report;

        public void Press(TabletReference tablet, IDeviceReport report)
        {
            IStateBinding? fireNow = null;
            lock (_gate)
            {
                if (_activeKind != 0) return; // already down
                long now = _clockMs();
                bool inWindow = _lastReleaseAt is long at && now - at <= WindowMs;
                if (!inWindow)
                {
                    _tapCount = 0;
                    _lastReleaseAt = null;
                }

                if (_tapCount == 2)
                {
                    // Triple press: cancel any pending double-press timer and fire Third at once.
                    _timer?.Dispose();
                    _timer = null;
                    ++_gen;
                    _tapCount = 0;
                    _lastReleaseAt = null;
                    _activeKind = 3;
                    _pressedAt = now;
                    fireNow = Third;
                }
                else if (_tapCount == 1)
                {
                    // Second press: wait up to WindowMs (if held past WindowMs, fire Second while held).
                    _timer?.Dispose();
                    _timer = null;
                    _activeKind = 2;
                    _secondHeld = false;
                    _pressedAt = now;
                    _tablet = tablet;
                    _report = report;
                    long gen = ++_gen;
                    if (Second != null)
                        _timer = _startTimer(Math.Clamp(WindowMs, 50, 2000), () => OnSecondHeld(gen));
                }
                else
                {
                    // First press: fire First immediately.
                    _timer?.Dispose();
                    _timer = null;
                    ++_gen;
                    _activeKind = 1;
                    _pressedAt = now;
                    _tapCount = 0;
                    _lastReleaseAt = null;
                    fireNow = First;
                }
            }
            fireNow?.Press(tablet, report);
        }

        public void Release(TabletReference tablet, IDeviceReport report)
        {
            IStateBinding? releaseNow = null;
            lock (_gate)
            {
                if (_activeKind == 0) return;
                long now = _clockMs();
                int kind = _activeKind;
                _activeKind = 0;

                if (kind == 1)
                {
                    releaseNow = First;
                    if (now - _pressedAt <= WindowMs)
                    {
                        _tapCount = 1;
                        _lastReleaseAt = now;
                    }
                    else
                    {
                        _tapCount = 0;
                        _lastReleaseAt = null;
                    }
                }
                else if (kind == 2)
                {
                    _timer?.Dispose();
                    _timer = null;
                    if (_secondHeld)
                    {
                        _secondHeld = false;
                        _tapCount = 0;
                        _lastReleaseAt = null;
                        releaseNow = Second;
                    }
                    else
                    {
                        // Short second tap: wait WindowMs for a third press; if none comes, fire Second.
                        _tapCount = 2;
                        _lastReleaseAt = now;
                        _tablet = tablet;
                        _report = report;
                        long gen = ++_gen;
                        if (Second != null)
                            _timer = _startTimer(Math.Clamp(WindowMs, 50, 2000), () => OnDoubleTimeout(gen));
                    }
                }
                else if (kind == 3)
                {
                    _tapCount = 0;
                    _lastReleaseAt = null;
                    releaseNow = Third;
                }
            }
            releaseNow?.Release(tablet, report);
        }

        private void OnSecondHeld(long gen)
        {
            TabletReference? tablet;
            IDeviceReport? report;
            lock (_gate)
            {
                if (_activeKind != 2 || _secondHeld || gen != _gen || Second == null) return;
                _secondHeld = true;
                tablet = _tablet;
                report = _report;
            }
            try
            {
                Second!.Press(tablet!, report!);
                _flush?.Invoke();
            }
            catch (Exception e)
            {
                Log.Write(nameof(TriplePressBinding), $"Double press action failed: {e.Message}", LogLevel.Warning);
            }
        }

        private void OnDoubleTimeout(long gen)
        {
            TabletReference? tablet;
            IDeviceReport? report;
            lock (_gate)
            {
                if (_activeKind != 0 || _tapCount != 2 || gen != _gen || Second == null) return;
                _tapCount = 0;
                _lastReleaseAt = null;
                _timer = null;
                tablet = _tablet;
                report = _report;
            }
            try
            {
                Second!.Press(tablet!, report!);
                _flush?.Invoke();
                Second!.Release(tablet!, report!);
                _flush?.Invoke();
            }
            catch (Exception e)
            {
                Log.Write(nameof(TriplePressBinding), $"Double press action failed: {e.Message}", LogLevel.Warning);
            }
        }

        private static IDisposable StartThreadingTimer(int ms, Action run) =>
            new Timer(_ => run(), null, ms, Timeout.Infinite);

        public override string ToString() =>
            Second != null ? $"{First} / double press: {Second} / triple press: {Third}" : $"{First} / triple press: {Third}";
    }
}
