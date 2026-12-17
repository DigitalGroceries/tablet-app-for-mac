using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;

namespace OpenTabletDriver.Desktop.Interop.Input
{
    /// <summary>
    /// Tablet App for Mac #338b (test build 2, Digital Groceries' Mac, 17 Dec 2026): a hovering pen pushed against the edge where the hidden
    /// Dock lives does not show the Dock, but the Dock opens as soon as the pen leaves the tablet's range (lifted, or moved beyond the active
    /// area) or clicks there. A replay of the very same pointer events from another process did open it, so the cause was not found in the
    /// events. Two ways round it, to compare in two test builds (Digital Groceries: "Buld 2 version with the 2 different hacks and lets compare
    /// them?"):
    /// <list type="bullet">
    /// <item><see cref="DockRevealMode.Pause"/> (Digital Groceries' idea: "Tell the app to disconnect / loose the pen for 1 second when it reaches
    /// A"): on arrival at the Dock's edge the pen's moves stop for <see cref="PauseMs"/>, as when the pen leaves the tablet; moving away from
    /// the edge ends the pause at once.</item>
    /// <item><see cref="DockRevealMode.Shortcut"/>: on arrival the driver presses macOS's own "Move focus to the Dock" shortcut (Control-F3),
    /// which shows a hidden Dock (and gives it the keyboard until a click or Escape).</item>
    /// </list>
    /// Only when the Dock hides itself (com.apple.dock autohide), only on the Dock's own side (bottom, left or right), and only on an outer
    /// edge (no screen beyond it). Once per arrival: the pen must go <see cref="RearmPx"/> away from the edge before it works again.
    /// </summary>
    public enum DockRevealMode { Off, Pause, Shortcut }

    public sealed class MacOSDockReveal
    {
        /// <summary>The build's choice (test build 3a = Pause, 3b = Shortcut).</summary>
        public static DockRevealMode Mode = DockRevealMode.Shortcut;   // test build 3b only (claude/v35-3b2)

        public const int LeadMs = 150;      // the edge push's first moves go out first
        public const int PauseMs = 1000;
        public const float LeavePx = 2f;    // further than this from the edge line: the pen has left the edge
        public const float RearmPx = 20f;   // further than this: a new arrival may reveal again

        public enum Side { None, Bottom, Left, Right }

        private readonly DockRevealMode _mode;
        private readonly Func<(bool AutoHide, Side Side)> _dock;
        private readonly Action _pressShortcut;
        private long? _arrivedAt;
        private bool _armed = true, _pressed;
        private long _dockReadAt = long.MinValue;
        private (bool AutoHide, Side Side) _dockState;

        public MacOSDockReveal(DockRevealMode mode, Func<(bool AutoHide, Side Side)>? dock = null, Action? pressShortcut = null)
        {
            _mode = mode;
            _dock = dock ?? ReadDock;
            _pressShortcut = pressShortcut ?? (() => ThreadPool.QueueUserWorkItem(_ => { try { PressMoveFocusToDock(); } catch (Exception) { } }));
        }

        /// <summary>Called for each new pen position (already clamped onto its screen). Returns true when this position must NOT be posted
        /// (Pause mode, during the pause).</summary>
        public bool Suppress(Vector2 clamped, IReadOnlyList<MacOSScreenEdge.Rect>? displays, long nowMs)
        {
            if (_mode == DockRevealMode.Off) return false;
            if (nowMs - _dockReadAt > 1000 || _dockReadAt == long.MinValue)
            {
                try { _dockState = _dock(); } catch (Exception) { _dockState = (false, Side.None); }
                _dockReadAt = nowMs;
            }
            if (!_dockState.AutoHide || _dockState.Side == Side.None) { _arrivedAt = null; return false; }

            var away = DistanceFromOuterEdge(clamped, displays, _dockState.Side);
            if (away > RearmPx) _armed = true;
            if (away > LeavePx) { _arrivedAt = null; _pressed = false; return false; }

            if (_arrivedAt == null)
            {
                if (!_armed) return false;
                _arrivedAt = nowMs;
                _armed = false;
                _pressed = false;
            }
            var since = nowMs - _arrivedAt.Value;
            if (since < LeadMs) return false;
            if (!_pressed)
            {
                _pressed = true;   // once per arrival (also marks the pause as logged)
                Note(_mode == DockRevealMode.Shortcut
                    ? $"#338b: pen at the hidden Dock's edge ({_dockState.Side}): pressed Control-F3 to show the Dock."
                    : $"#338b: pen at the hidden Dock's edge ({_dockState.Side}): pen moves paused for {PauseMs} ms to let the Dock show.");
                if (_mode == DockRevealMode.Shortcut) { try { _pressShortcut(); } catch (Exception) { } }
            }
            if (_mode == DockRevealMode.Shortcut) return false;
            return since < LeadMs + PauseMs;
        }

        /// <summary>How far (px) the position is from the given side's edge line of its screen, when that edge is an outer one at this point;
        /// float.MaxValue when it is not near an outer edge on that side.</summary>
        public static float DistanceFromOuterEdge(Vector2 p, IReadOnlyList<MacOSScreenEdge.Rect>? displays, Side side)
        {
            if (displays is not { Count: > 0 }) return float.MaxValue;
            foreach (var r in displays)
            {
                if (p.X < r.Position.X || p.X > r.Position.X + r.Size.X || p.Y < r.Position.Y || p.Y > r.Position.Y + r.Size.Y) continue;
                var max = r.Position + r.Size - new Vector2(MacOSScreenEdge.Inset, MacOSScreenEdge.Inset);
                Vector2 beyond; float d;
                switch (side)
                {
                    case Side.Bottom: d = max.Y - p.Y; beyond = new Vector2(p.X, r.Position.Y + r.Size.Y + 1); break;
                    case Side.Left: d = p.X - r.Position.X; beyond = new Vector2(r.Position.X - 1, p.Y); break;
                    case Side.Right: d = max.X - p.X; beyond = new Vector2(r.Position.X + r.Size.X + 1, p.Y); break;
                    default: return float.MaxValue;
                }
                foreach (var o in displays)
                    if (beyond.X >= o.Position.X && beyond.X < o.Position.X + o.Size.X && beyond.Y >= o.Position.Y && beyond.Y < o.Position.Y + o.Size.Y)
                        return float.MaxValue;   // another screen continues there: not where a Dock can be pushed open
                return Math.Max(0, d);
            }
            return float.MaxValue;
        }

        private static void Note(string text)
        {
            try { OpenTabletDriver.Plugin.Log.Write("MacOSDockReveal", text, OpenTabletDriver.Plugin.LogLevel.Info); } catch (Exception) { }
        }

        // ── macOS ────────────────────────────────────────────────────────────────────────────────────────────────────
        private const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        private const string CG = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
        [DllImport(CF)] private static extern IntPtr CFStringCreateWithCString(IntPtr alloc, string s, uint encoding);
        [DllImport(CF)] private static extern IntPtr CFPreferencesCopyAppValue(IntPtr key, IntPtr app);
        [DllImport(CF)] private static extern bool CFPreferencesGetAppBooleanValue(IntPtr key, IntPtr app, out bool valid);
        [DllImport(CF)] private static extern bool CFPreferencesAppSynchronize(IntPtr app);
        [DllImport(CF)] private static extern bool CFStringGetCString(IntPtr s, byte[] buffer, long size, uint encoding);
        [DllImport(CF)] private static extern void CFRelease(IntPtr p);
        [DllImport(CG)] private static extern IntPtr CGEventSourceCreate(int state);
        [DllImport(CG)] private static extern IntPtr CGEventCreateKeyboardEvent(IntPtr source, ushort key, bool down);
        [DllImport(CG)] private static extern void CGEventSetFlags(IntPtr e, ulong flags);
        [DllImport(CG)] private static extern void CGEventPost(uint tap, IntPtr e);
        private const uint Utf8 = 0x08000100;

        /// <summary>The Dock's own settings: does it hide itself, and which side is it on (bottom when not set).</summary>
        public static (bool AutoHide, Side Side) ReadDock()
        {
            if (!OperatingSystem.IsMacOS()) return (false, Side.None);
            var app = CFStringCreateWithCString(IntPtr.Zero, "com.apple.dock", Utf8);
            var kHide = CFStringCreateWithCString(IntPtr.Zero, "autohide", Utf8);
            var kSide = CFStringCreateWithCString(IntPtr.Zero, "orientation", Utf8);
            try
            {
                CFPreferencesAppSynchronize(app);
                var hide = CFPreferencesGetAppBooleanValue(kHide, app, out var valid) && valid;
                var side = Side.Bottom;
                var v = CFPreferencesCopyAppValue(kSide, app);
                if (v != IntPtr.Zero)
                {
                    var buf = new byte[32];
                    if (CFStringGetCString(v, buf, buf.Length, Utf8))
                    {
                        var s = System.Text.Encoding.UTF8.GetString(buf).TrimEnd('\0');
                        side = s == "left" ? Side.Left : s == "right" ? Side.Right : Side.Bottom;
                    }
                    CFRelease(v);
                }
                return (hide, side);
            }
            finally { CFRelease(kSide); CFRelease(kHide); CFRelease(app); }
        }

        /// <summary>Control-F3 ("Move focus to the Dock"), as a keyboard sends it.</summary>
        public static void PressMoveFocusToDock()
        {
            const ushort F3 = 99;
            const ulong Control = 0x40000, Fn = 0x800000;
            var src = CGEventSourceCreate(1);   // the HID system state
            try
            {
                foreach (var down in new[] { true, false })
                {
                    var e = CGEventCreateKeyboardEvent(src, F3, down);
                    CGEventSetFlags(e, Control | Fn);
                    CGEventPost(0, e);
                    CFRelease(e);
                    if (down) Thread.Sleep(20);
                }
            }
            finally { if (src != IntPtr.Zero) CFRelease(src); }
        }
    }
}
