using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenTabletDriver.Native.OSX;
using OpenTabletDriver.Native.OSX.Input;
using OpenTabletDriver.Plugin.Platform.Pointer;

namespace OpenTabletDriver.Desktop.Interop.Input.Absolute
{
    using static OSX;

    public class MacOSAbsolutePointer : MacOSVirtualMouse, IAbsolutePointer
    {
        private Vector2 _offset;
        private Vector2? _lastPos;
        private Vector2? _delta;
        private long? _edgeSince;   // #338: when the pen stopped on an outer edge
        private readonly MacOSDockReveal _dockReveal = new(MacOSDockReveal.Mode);   // #338b

        public MacOSAbsolutePointer()
        {
            var virtualScreen = DesktopInterop.VirtualScreen
                                ?? throw new InvalidOperationException("Could not get virtual screen");
            var primary = virtualScreen.Displays.First();
            _offset = primary.Position;
            // Display bounds in macOS global coordinates (the primary display's top left is 0,0).
            _displays = virtualScreen.Displays
                .Select(d => new MacOSScreenEdge.Rect(d.Position - _offset, new Vector2(d.Width, d.Height)))
                .ToArray();
            _virtualScreen = new MacOSScreenEdge.Rect(-_offset, new Vector2(virtualScreen.Width, virtualScreen.Height));
        }

        private readonly MacOSScreenEdge.Rect[] _displays;
        private readonly MacOSScreenEdge.Rect _virtualScreen;
        private readonly List<MacOSScreenEdge.Rect> _masks = new();
        private long _masksChecked;
        private long _masksStamp = -1;

        /// <summary>The boxes in the file ScreenMasks.FilePath writes, in the frame this pointer works in. Version 35 (Digital Groceries'
        /// 3a8 test, 19 Dec 2026: corner patches still let the pen into the corners): the app writes the boxes in macOS global
        /// coordinates (the main screen's top left is 0,0), the same frame as <see cref="_displays"/>, so they are taken as they are.
        /// They used to have the main screen's offset taken off a second time: with a screen above the main one every box sat that
        /// screen's height too high, so no corner was covered.</summary>
        public static List<MacOSScreenEdge.Rect> MasksFromFile(string? text) => MacOSScreenEdge.ParseMasks(text);

        // Same file ScreenMasks.FilePath writes (see MasksFromFile for its frame).
        private void RefreshMasks()
        {
            var now = Environment.TickCount64;
            if (now - _masksChecked < 200) return;
            _masksChecked = now;
            try
            {
                var path = Path.Combine(Path.GetTempPath(), "OpenTabletArtist", "screen-masks");
                if (!File.Exists(path)) { _masks.Clear(); _masksStamp = 0; return; }
                var stamp = File.GetLastWriteTimeUtc(path).Ticks;
                if (stamp == _masksStamp) return;
                _masksStamp = stamp;
                _masks.Clear();
                _masks.AddRange(MacOSScreenEdge.SnapMasksToScreenEdges(MasksFromFile(File.ReadAllText(path)), _displays));   // no thin gap at a screen edge
            }
            catch { /* a half-written file is read on the next pass */ }
        }

        protected override System.Collections.Generic.IReadOnlyList<MacOSScreenEdge.Rect>? DisplayRects => _displays;

        protected override bool UseClickJitterGate => true;

        public void SetPosition(Vector2 pos)
        {
            // Version 25 (OTD #4726): keep the pointer 1/64 px inside the display so the Dock and hot corners trigger.
            var newPos = MacOSScreenEdge.Clamp(pos - _offset, _displays, _virtualScreen);
            newPos = MacOSScreenEdge.SnapToOuterEdge(newPos, _displays);   // V35 #338c: every outer edge and corner reachable
            RefreshMasks();
            if (_masks.Count > 0) newPos = MacOSScreenEdge.Exclude(newPos, _masks, _displays);   // 19 Dec 2026: only out onto a display
            _delta = newPos - _lastPos;
            // Version 35 (#338): at an outer edge, report a push outwards, as a mouse does, so the hidden Dock shows. Only for the
            // first PushMs after the pen stops there (OpenGrok's review: a pen parked on the edge, or in a hot corner, must not push
            // for ever: apps that add up deltas would see a steady drift).
            if (_delta is { } d)
            {
                var pushed = MacOSScreenEdge.EdgePush(newPos, d, _displays);
                if (pushed != d)
                {
                    long now = System.Environment.TickCount64;
                    _edgeSince ??= now;
                    if (now - _edgeSince.Value <= MacOSScreenEdge.PushMs) _delta = pushed;
                }
                else _edgeSince = null;
            }
            _lastPos = newPos;

            // #338b: at the hidden Dock's edge, pause the pen's moves for a moment (or press the Dock shortcut), see MacOSDockReveal.
            if (_dockReveal.Suppress(newPos, _displays, System.Environment.TickCount64))
                return;

            QueuePendingPosition(newPos.X, newPos.Y);
        }

        protected override void SetPendingPosition(IntPtr mouseEvent, float x, float y)
        {
            CGEventSetLocation(mouseEvent, new CGPoint(x, y));
            if (_delta is not null)
            {
                // #338: the whole-pixel fields too, as a real mouse sets them (deskflow #3992 / input-leap set both); the exact
                // values are set last so they are the ones kept.
                CGEventSetIntegerValueField(mouseEvent, CGEventField.mouseEventDeltaX, (long)MathF.Round(_delta.Value.X));
                CGEventSetIntegerValueField(mouseEvent, CGEventField.mouseEventDeltaY, (long)MathF.Round(_delta.Value.Y));
                CGEventSetDoubleValueField(mouseEvent, CGEventField.mouseEventDeltaX, _delta.Value.X);
                CGEventSetDoubleValueField(mouseEvent, CGEventField.mouseEventDeltaY, _delta.Value.Y);
            }
        }

        protected override void QueuePendingPositionFromSystem()
        {
            var eventRef = CGEventCreate(IntPtr.Zero);
            var pos = CGEventGetLocation(eventRef);
            CFRelease(eventRef);
            QueuePendingPosition((float)pos.x, (float)pos.y);
        }

        protected override void ResetPendingPosition(IntPtr mouseEvent)
        {
            _lastPos = null;
            _delta = null;
            _edgeSince = null;
        }
    }
}
