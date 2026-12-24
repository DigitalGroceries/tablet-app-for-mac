using System;
using System.Diagnostics;
using System.Numerics;
using OpenTabletDriver.Desktop.Interop.Input.Keyboard;
using OpenTabletDriver.Native.OSX;
using OpenTabletDriver.Native.OSX.Input;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Platform.Pointer;

namespace OpenTabletDriver.Desktop.Interop.Input
{
    using static OSX;

    public abstract class MacOSVirtualMouse : IMouseButtonHandler, IMouseScrollHandler, ISynchronousPointer, ITiltHandler, IRotationHandler, IEraserHandler, IPressureHandler, IMouseDoubleClickHandler, IHeldButtonReleaser
    {
        private const int ProximityExpiresDurationInMs = 200;

        // The capabilityMask is essential for Adobe software to recognize tablet pressure sensitivity,
        // a feature specific to Wacom devices.
        private const WacomCapabilityMask TabletCapabilityMask = WacomCapabilityMask.absXBitMask |
                                                                  WacomCapabilityMask.absYBitMask |
                                                                  WacomCapabilityMask.buttonsBitMask |
                                                                  WacomCapabilityMask.pressureBitMask |
                                                                  WacomCapabilityMask.tiltXBitMask |
                                                                  WacomCapabilityMask.tiltYBitMask |
                                                                  WacomCapabilityMask.rotationBitMask |
                                                                  WacomCapabilityMask.deviceIdBitMask;

        // https://www.wacomeng.com/mac/Developers%20Guide.htm#vendorPointerType
        private const long VendorPointerType = 0x802; // General Stylus

        // A non-zero deviceId is essential for Adobe software to map tablet events to their
        // corresponding capabilities. Randomly generated and hopefully do not conflict with another driver.
        private const long DeviceId = 5303613955435230461;

        private int _currButtonStates;
        private int _prevButtonStates;
        private float? _pendingX;
        private float? _pendingY;
        private int? _scrollDeltaX;
        private int? _scrollDeltaY;
        private float? _pressure;
        private Vector2? _tilt;
        private float? _rotationDegrees;   // V36 item 24: Art Pen barrel rotation, 0-360
        private bool? _isEraser;
        private CGMouseButton _lastButton;
        private readonly DoubleClickState _doubleClick = new();
        private readonly ClickJitterGate _clickJitter = new();
        private readonly Stopwatch _stopWatch;
        private readonly Stopwatch _doubleClickClock;
        private readonly IntPtr _eventSource;
        private IntPtr _mouseEvent;
        private readonly MacOSVirtualKeyboard _keyboard;

        /// <inheritdoc />
        public int DoubleClickMoveTolerance
        {
            get => _doubleClick.MoveTolerance;
            set => _doubleClick.MoveTolerance = DoubleClickState.ClampTolerance(value);
        }

        /// <summary>Double Click Fix UI 0..100 (0 = gate off, 50 = 1 mm, 100 = 2 mm).</summary>
        public int DoubleClickFix { get; set; } = ClickJitterGate.UiDefault;

        /// <summary>Live absolute mapping: desktop pixels per tablet millimetre.</summary>
        public double PixelsPerMillimetre { get; set; }

        /// <summary>Absolute mapped pointer only. Relative / mouse mode leaves jitter unfiltered.</summary>
        protected virtual bool UseClickJitterGate => false;

        public MacOSVirtualMouse()
        {
            _doubleClick.IntervalMs = GetDoubleClickInterval() * 1000;
            _doubleClick.MoveTolerance = DoubleClickState.DefaultMoveTolerance;
            _stopWatch = new Stopwatch();
            _stopWatch.Start();
            _doubleClickClock = Stopwatch.StartNew();
            _eventSource = CGEventSourceCreate(CGEventSourceStatePrivate);
            _mouseEvent = CGEventCreate(_eventSource);
            _keyboard = DesktopInterop.VirtualKeyboard as MacOSVirtualKeyboard
                        ?? throw new InvalidOperationException("Could not get virtual keyboard");
        }

        /// <inheritdoc />
        public void PostDoubleClick()
        {
            // Tablet App for Mac (#73): the double-click below is four raw events that bypass the held-button
            // bookkeeping. While the pen tip (or a Left click binding) holds the left button, they would let
            // macOS's left button go while this mouse still believes it is held, and the real "up" later would
            // be a second, unmatched one. A double-click in the middle of a held button has no sensible
            // meaning, so it is skipped, and said so in the log.
            if (IsButtonSet(_prevButtonStates, CGMouseButton.kCGMouseButtonLeft))
            {
                Log.Write("MacOSVirtualMouse", "Double Click skipped: the left button is held down by the pen.", LogLevel.Info);
                return;
            }
            if (!_pendingX.HasValue || !_pendingY.HasValue)
                QueuePendingPositionFromSystem();
            // Tablet App for Mac (Maxime, 11 Nov): in Mouse-like (relative) mode the pending values are movement,
            // not a place on screen. Using them as the click position sent the double-click (and the pointer)
            // to the top-left corner of the screen. ClickPosition turns them into the real click position:
            // unchanged in absolute mode, pointer + movement in relative mode.
            var click = ClickPosition(_pendingX ?? 0, _pendingY ?? 0);
            var pos = new CGPoint(click.X, click.Y);
            var at = CursorLocation();
            MacOSAppActivator.ActivateAt(new Vector2((float)at.x, (float)at.y), DisplayRects);
            // V36 item 47 (Grok Bot's review): the Double Click binding's own clicks get event numbers too, one per click.
            var first = _eventNumbers.Down(0);
            PostClickEvent(CGEventType.kCGEventLeftMouseDown, pos, clickState: 1, first);
            PostClickEvent(CGEventType.kCGEventLeftMouseUp, pos, clickState: 1, _eventNumbers.Up(0));
            var second = _eventNumbers.Down(0);
            PostClickEvent(CGEventType.kCGEventLeftMouseDown, pos, clickState: 2, second);
            PostClickEvent(CGEventType.kCGEventLeftMouseUp, pos, clickState: 2, _eventNumbers.Up(0));
            // A synthesised double-click must not leave a pending tip double-tap sequence.
            _doubleClick.Reset();
        }

        private readonly MacOSMouseEventNumbers _eventNumbers = new();

        // V36 item 47 hack: over Messages (MacOSPlainClickApps) the pen's events go out as plain mouse events. Looked up at most every
        // 300 ms and on every button change, from the window under the pointer.
        private bool _plainClicks;
        private string? _plainClicksApp;
        private readonly Stopwatch _plainClicksClock = Stopwatch.StartNew();
        private const int PlainClicksRefreshMs = 300;

        private void RefreshPlainClicks(bool force)
        {
            if (!force && _plainClicksClock.ElapsedMilliseconds < PlainClicksRefreshMs) return;
            _plainClicksClock.Restart();
            var at = CursorLocation();
            var id = MacOSAppActivator.BundleIdAt(new Vector2((float)at.x, (float)at.y), DisplayRects);
            var plain = MacOSPlainClickApps.Contains(id);
            if (plain == _plainClicks) return;
            _plainClicks = plain;
            Log.Write("MacOSVirtualMouse", plain
                ? $"Pen over {id}: its clicks are sent as plain mouse clicks (no pen data)."
                : $"Pen left {_plainClicksApp}: pen data is sent again.", LogLevel.Info);
            _plainClicksApp = plain ? id : null;
        }

        private void PostClickEvent(CGEventType type, CGPoint pos, int clickState, long eventNumber)
        {
            var evt = CGEventCreateMouseEvent(_eventSource, type, pos, CGMouseButton.kCGMouseButtonLeft);
            CGEventSetIntegerValueField(evt, CGEventField.mouseEventClickState, clickState);
            CGEventSetIntegerValueField(evt, CGEventField.mouseEventNumber, eventNumber);
            CGEventPost(CGEventTapLocation.kCGHIDEventTap, evt);
            CFRelease(evt);
        }

        public void MouseDown(MouseButton button)
        {
            if (!_pendingX.HasValue)
                QueuePendingPositionFromSystem();
            SetButtonState(ref _currButtonStates, ToCGMouseButton(button), true);
        }

        public void MouseUp(MouseButton button)
        {
            if (!_pendingX.HasValue)
                QueuePendingPositionFromSystem();
            SetButtonState(ref _currButtonStates, ToCGMouseButton(button), false);
        }

        public void ScrollVertically(int amount)
        {
            _scrollDeltaX = -amount;
        }

        public void ScrollHorizontally(int amount)
        {
            _scrollDeltaY = -amount;
        }

        public void Flush()
        {
            if (_currButtonStates != _prevButtonStates)
            {
                // keys here just changed, no drag event should be sent
                ProcessKeyStates(_prevButtonStates, _currButtonStates);
                _prevButtonStates = _currButtonStates;
            }
            else if (DrainPendingPosition() is { } position)
            {
                var dropDrag = false;
                if (UseClickJitterGate
                    && _lastButton == CGMouseButton.kCGMouseButtonLeft
                    && IsButtonSet(_currButtonStates, CGMouseButton.kCGMouseButtonLeft))
                {
                    var emit = _clickJitter.FilterDrag(position, _doubleClickClock.ElapsedMilliseconds);
                    if (emit is null)
                        dropDrag = true;
                    else
                    {
                        position = emit.Value;
                        LogClickJitterIfCompleted();
                    }
                }

                if (!dropDrag)
                {
                    // can send drag here
                    var lastButtonSet = IsButtonSet(_currButtonStates, _lastButton);
                    var cgEventType = ToDragCGEventType(_lastButton, lastButtonSet);
                    CGEventSetType(_mouseEvent, cgEventType);
                    SetPendingPosition(_mouseEvent, position.X, position.Y);
                    // V36 item 47: a drag carries the number of the press it belongs to; a plain move carries none.
                    CGEventSetIntegerValueField(_mouseEvent, CGEventField.mouseEventNumber,
                        lastButtonSet ? _eventNumbers.Held((int)_lastButton) : 0);
                    ApplyTabletValues();
                    PostEvent();
                }
            }
            if (_scrollDeltaX.HasValue || _scrollDeltaY.HasValue)
            {
                var scrollEventRef = CGEventCreateScrollWheelEvent2(IntPtr.Zero, CGScrollEventUnit.kCGScrollEventUnitPixel, 2, _scrollDeltaX ?? 0, _scrollDeltaY ?? 0, 0);
                CGEventPost(CGEventTapLocation.kCGHIDEventTap, scrollEventRef);
                CFRelease(scrollEventRef);
                _scrollDeltaX = _scrollDeltaY = null;
            }
        }

        public void Reset()
        {
            // Send an up for every button macOS was told is down. Tablet App for Mac (#73): this used the
            // requested state (_currButtonStates) as "what is held". When it differed from what was posted (the
            // left button held, a Right click binding pressed in the same report as the pen leaving), the up for
            // the left button was never posted and macOS kept it pressed.
            if (_prevButtonStates != 0 || _currButtonStates != 0)
            {
                ProcessKeyStates(_prevButtonStates, 0);
                _prevButtonStates = 0;
                _currButtonStates = 0;
            }
        }

        public void SetEraser(bool isEraser)
        {
            if (_isEraser.HasValue && _isEraser.Value == isEraser)
                return;

            var previous = _isEraser;
            _isEraser = isEraser;

            // Immediately post proximity events to notify applications of the tool change,
            // mirroring how Linux EvdevVirtualTablet sends the tool switch event right away.
            // Tablet App for Mac (#89, Daniel): the old tool leaves proximity first, as a real pen does when it
            // is turned over. GTK apps (GIMP) keep the tool that entered first active until it leaves, so
            // without the leave every point after the turn still came from the pen and GIMP never switched
            // to the eraser's tool (gtk-3-24 gdk/quartz/gdkdevicemanager-core-quartz.c).
            foreach (var (eraser, enter) in MacOSProximity.ToolChange(previous, isEraser))
                PostProximityEvent(eraser, enter);

            // Reset the stopwatch so ApplyTabletValues doesn't redundantly re-send
            // a proximity event on the next frame.
            _stopWatch.Restart();
        }

        public void SetTilt(Vector2 tilt)
        {
            _tilt = tilt;
        }

        /// <summary>V36 item 24 (Digital Groceries 21 Dec 2026: "Can we do something similar but better"): barrel rotation reaches Mac apps
        /// (before, only Linux sent it). <paramref name="percentage"/> 0-1 of a full turn.</summary>
        public void SetRotation(float percentage)
        {
            _rotationDegrees = RotationDegreesFor(percentage);
        }

        /// <summary>V36 item 67 (Digital Groceries 24 Dec 2026: "check if the barell rotation isnt wrong as well"): the degrees Mac apps
        /// receive for <paramref name="percentage"/> (0-1 of the pen's range, as the output mode sends it). The pen's own zero (its front
        /// toward the top of the tablet, as Wacom's driver and Linux report it) is the MIDDLE of that range, so half is 0 degrees. Before,
        /// the bottom of the range was 0 and every angle reached apps half a turn off.</summary>
        public static float RotationDegreesFor(float percentage)
        {
            var turn = percentage - 0.5f;
            return ((turn % 1f) + 1f) % 1f * 360f;
        }

        private static CGPoint CursorLocation()
        {
            var e = CGEventCreate(IntPtr.Zero);
            var p = CGEventGetLocation(e);
            CFRelease(e);
            return p;
        }

        /// <summary>Display bounds in macOS global coordinates, when known (used to recognise the Dock overlay).</summary>
        protected virtual System.Collections.Generic.IReadOnlyList<MacOSScreenEdge.Rect>? DisplayRects => null;

        protected abstract void SetPendingPosition(IntPtr mouseEvent, float x, float y);
        protected abstract void ResetPendingPosition(IntPtr mouseEvent);

        // binding can be triggered by auxiliary buttons and cursor might be moved by other devices.
        // in such case we fetch the position from system.
        protected abstract void QueuePendingPositionFromSystem();

        protected void QueuePendingPosition(float x, float y)
        {
            _pendingX = x;
            _pendingY = y;
            // Hover between taps must not break a double-click; only movement while a button is held
            // (a drag) invalidates the click count.
            _doubleClick.OnPosition(ClickPosition(x, y), buttonHeld: _currButtonStates != 0);
        }

        /// <summary>Tablet App for Mac (#36): the screen point a pending position stands for, used to count
        /// double-clicks. Absolute mode queues screen points already. Relative mode queues movement (deltas),
        /// which made every click within the double-click time count as a double, triple… click and a drag
        /// never break the count, so it turns them into screen points.</summary>
        protected virtual Vector2 ClickPosition(float x, float y) => new(x, y);

        /// <summary>Tablet App for Mac (#36): this mouse has posted a button down that it hasn't let go yet.</summary>
        public bool HasHeldButtons => _prevButtonStates != 0;

        /// <summary>Tablet App for Mac (#36, #73): post an up, where the pointer is now, for every button this
        /// mouse posted down and hasn't let go. The daemon calls it before it replaces this mouse with a new
        /// one on a settings change, so macOS is never left holding a button that no one will release.</summary>
        public void ReleaseHeldButtons()
        {
            if (_prevButtonStates == 0)
                return;
            QueuePendingPositionFromSystem();
            ProcessKeyStates(_prevButtonStates, 0);
            _prevButtonStates = 0;
            _currButtonStates = 0;
        }

        public void SetPressure(float percentage)
        {
            _pressure = percentage;
        }

        private void PostProximityEvent() => PostProximityEvent(_isEraser ?? false, enter: true);

        private void PostProximityEvent(bool eraser, bool enter)
        {
            var pointerType = eraser
                ? NSPointingDeviceType.Eraser
                : NSPointingDeviceType.Pen;

            var proximityEvent = CGEventCreate(_eventSource);
            CGEventSetType(proximityEvent, CGEventType.kCGEventTabletProximity);
            CGEventSetIntegerValueField(proximityEvent, CGEventField.tabletProximityEventEnterProximity, enter ? 1 : 0);
            CGEventSetIntegerValueField(proximityEvent, CGEventField.tabletProximityEventPointerType, (long)pointerType);
            CGEventSetIntegerValueField(proximityEvent, CGEventField.tabletProximityEventCapabilityMask, (long)TabletCapabilityMask);
            CGEventSetIntegerValueField(proximityEvent, CGEventField.tabletProximityEventDeviceID, DeviceId);
            CGEventSetIntegerValueField(proximityEvent, CGEventField.tabletProximityEventVendorPointerType, VendorPointerType);

            CGEventPost(CGEventTapLocation.kCGHIDEventTap, proximityEvent);
            CFRelease(proximityEvent);
        }

        private Vector2? DrainPendingPosition()
        {
            if (_pendingX.HasValue && _pendingY.HasValue)
            {
                var vector2 = new Vector2(_pendingX.Value, _pendingY.Value);
                _pendingX = null;
                _pendingY = null;
                return vector2;
            }

            return null;
        }

        private void ProcessKeyStates(int prevButtonStates, int currButtonStates)
        {
            for (int i = 0; i < 5; i++)
            {
                var button = (CGMouseButton)i;
                var currState = IsButtonSet(currButtonStates, button);
                var prevState = IsButtonSet(prevButtonStates, button);

                if (currState != prevState)
                {
                    int clickState;
                    if (currState)
                    {
                        // No pending position (e.g. an earlier button in this report drained it): use the
                        // last known position, not Vector2.Zero, so the click count isn't reset.
                        var down = _doubleClick.DownPosition(_pendingX.HasValue && _pendingY.HasValue
                            ? ClickPosition(_pendingX.Value, _pendingY.Value)
                            : null);
                        clickState = _doubleClick.OnMouseDown(down, _doubleClickClock.ElapsedMilliseconds);
                        if (UseClickJitterGate && button == CGMouseButton.kCGMouseButtonLeft)
                            _clickJitter.OnTipDown(down, _doubleClickClock.ElapsedMilliseconds, DoubleClickFix, PixelsPerMillimetre);
                    }
                    else
                    {
                        // Post the same click count as the matching down, then update invalidation state.
                        clickState = _doubleClick.ClickState;
                        _doubleClick.OnMouseUp(_doubleClickClock.ElapsedMilliseconds);
                    }

                    // prepare the mouse event, we reset it here in case
                    // it's a relative event
                    ResetPendingPosition(_mouseEvent);

                    // propagate pending position to mouseEvent
                    var cgEventType = ToNoDragCGEventType(button, currState);
                    CGEventSetType(_mouseEvent, cgEventType);
                    var hasPosition = false;
                    var isLeftUp = !currState && button == CGMouseButton.kCGMouseButtonLeft;
                    if (DrainPendingPosition() is { } position)
                    {
                        if (UseClickJitterGate && isLeftUp)
                            position = _clickJitter.OnTipUp(position, _doubleClickClock.ElapsedMilliseconds);
                        SetPendingPosition(_mouseEvent, position.X, position.Y);
                        hasPosition = true;
                    }
                    else if (UseClickJitterGate && isLeftUp && _clickJitter.IsGating)
                    {
                        var fallback = _doubleClick.LastKnownPosition ?? _clickJitter.DownPosition;
                        var up = _clickJitter.OnTipUp(fallback, _doubleClickClock.ElapsedMilliseconds);
                        SetPendingPosition(_mouseEvent, up.X, up.Y);
                        hasPosition = true;
                    }
                    if (UseClickJitterGate && isLeftUp)
                        LogClickJitterIfCompleted();
                    // Version 25: on macOS 27 a posted left click raises the window under it without activating
                    // its app. Activate that app first (fails open: the click is posted as before).
                    if (currState && button == CGMouseButton.kCGMouseButtonLeft)
                    {
                        var at = hasPosition ? CGEventGetLocation(_mouseEvent) : CursorLocation();
                        MacOSAppActivator.ActivateAt(new Vector2((float)at.x, (float)at.y), DisplayRects);
                    }
                    CGEventSetIntegerValueField(_mouseEvent, CGEventField.mouseEventButtonNumber, i);
                    CGEventSetIntegerValueField(_mouseEvent, CGEventField.mouseEventClickState, clickState); // clickState should be set to 1 (or more) during up, down, and drag events
                    // V36 item 47: every press gets a new event number, and its up the same one, as with a real mouse (Messages pairs them).
                    CGEventSetIntegerValueField(_mouseEvent, CGEventField.mouseEventNumber, currState ? _eventNumbers.Down(i) : _eventNumbers.Up(i));
                    ApplyTabletValues();
                    PostEvent();
                    _lastButton = button;
                }
            }

            if (currButtonStates == 0)
            {
                // no buttons are pressed, reset button to 0
                CGEventSetIntegerValueField(_mouseEvent, CGEventField.mouseEventButtonNumber, 0);
            }
        }

        private static CGMouseButton ToCGMouseButton(MouseButton button)
        {
            return button switch
            {
                MouseButton.Left => CGMouseButton.kCGMouseButtonLeft,
                MouseButton.Right => CGMouseButton.kCGMouseButtonRight,
                MouseButton.Middle => CGMouseButton.kCGMouseButtonCenter,
                MouseButton.Backward => CGMouseButton.kCGMouseButtonBackward,
                MouseButton.Forward => CGMouseButton.kCGMouseButtonForward,
                _ => throw new ArgumentException("Invalid mouse button", nameof(button))
            };
        }

        private static CGEventType ToNoDragCGEventType(CGMouseButton button, bool state)
        {
            return (button, state) switch
            {
                (CGMouseButton.kCGMouseButtonLeft, true) => CGEventType.kCGEventLeftMouseDown,
                (CGMouseButton.kCGMouseButtonLeft, false) => CGEventType.kCGEventLeftMouseUp,
                (CGMouseButton.kCGMouseButtonRight, true) => CGEventType.kCGEventRightMouseDown,
                (CGMouseButton.kCGMouseButtonRight, false) => CGEventType.kCGEventRightMouseUp,
                (_, true) => CGEventType.kCGEventOtherMouseDown,
                (_, false) => CGEventType.kCGEventOtherMouseUp,
            };
        }

        private static CGEventType ToDragCGEventType(CGMouseButton button, bool state)
        {
            return (button, state) switch
            {
                (CGMouseButton.kCGMouseButtonLeft, true) => CGEventType.kCGEventLeftMouseDragged,
                (CGMouseButton.kCGMouseButtonRight, true) => CGEventType.kCGEventRightMouseDragged,
                (_, true) => CGEventType.kCGEventOtherMouseDragged,
                (_, false) => CGEventType.kCGEventMouseMoved,
            };
        }

        private static bool IsButtonSet(int buttonStates, CGMouseButton button)
        {
            return (buttonStates & (1 << (int)button)) != 0;
        }

        private static void SetButtonState(ref int buttonStates, CGMouseButton button, bool state)
        {
            if (state)
                buttonStates |= 1 << (int)button;
            else
                buttonStates &= ~(1 << (int)button);
        }

        private void ApplyTabletValues()
        {
            // V36 item 47 hack: over Messages, a plain mouse event (no subtype, no tablet fields, no proximity), pressure as a mouse gives it.
            RefreshPlainClicks(force: _currButtonStates != _prevButtonStates);
            if (_plainClicks)
            {
                CGEventSetDoubleValueField(_mouseEvent, CGEventField.mouseEventPressure, _currButtonStates != 0 ? 1.0 : 0.0);
                ApplyEventFlags();
                return;
            }

            // Send proximity events if there are no reports for a while.
            if (_currButtonStates == 0 && _prevButtonStates == 0)
            {
                var elapsed = _stopWatch.ElapsedMilliseconds;
                _stopWatch.Restart();
                if (elapsed > ProximityExpiresDurationInMs)
                {
                    var pointerType = _isEraser ?? false
                        ? NSPointingDeviceType.Eraser
                        : NSPointingDeviceType.Pen;

                    PostProximityEvent();

                    CGEventSetIntegerValueField(_mouseEvent, CGEventField.mouseEventSubtype, (long)CGMouseEventSubtype.TabletProximity);
                    CGEventSetIntegerValueField(_mouseEvent, CGEventField.tabletProximityEventEnterProximity, 1);
                    CGEventSetIntegerValueField(_mouseEvent, CGEventField.tabletProximityEventPointerType, (long)pointerType);
                    CGEventSetIntegerValueField(_mouseEvent, CGEventField.tabletProximityEventCapabilityMask, (long)TabletCapabilityMask);
                    CGEventSetIntegerValueField(_mouseEvent, CGEventField.tabletProximityEventDeviceID, DeviceId);
                    CGEventSetIntegerValueField(_mouseEvent, CGEventField.tabletProximityEventVendorPointerType, VendorPointerType);

                    return;
                }
            }

            // Qt < 5.9 interprets kCGTabletEventPointButtons as left, right, middle mouse click.
            // see https://codereview.qt-project.org/c/qt/qtbase/+/180717
            int buttons = 0;
            if (IsButtonSet(_currButtonStates, CGMouseButton.kCGMouseButtonLeft))
                buttons |= 1;
            else if (IsButtonSet(_currButtonStates, CGMouseButton.kCGMouseButtonRight))
                buttons |= 2;
            else if (IsButtonSet(_currButtonStates, CGMouseButton.kCGMouseButtonCenter))
                buttons |= 4;

            CGEventSetDoubleValueField(_mouseEvent, CGEventField.mouseEventPressure, _pressure ?? 1.0);

            CGEventSetIntegerValueField(_mouseEvent, CGEventField.mouseEventSubtype, (long)CGMouseEventSubtype.TabletPoint);
            // The fields of tabletEvent can only be set after the subtype is defined.
            CGEventSetIntegerValueField(_mouseEvent, CGEventField.tabletEventPointButtons, buttons);
            CGEventSetIntegerValueField(_mouseEvent, CGEventField.tabletEventDeviceID, DeviceId);
            CGEventSetDoubleValueField(_mouseEvent, CGEventField.tabletEventPointPressure, _pressure ?? 1.0);

            if (_tilt != null)
            {
                CGEventSetDoubleValueField(_mouseEvent, CGEventField.tabletEventTiltX, _tilt.Value.X / 90.0);
                // TiltY is inverted on MacOS
                // see https://github.com/chromium/chromium/blob/62f1a92b04c1172431a64d581be9e64742c81576/content/browser/renderer_host/input/web_input_event_builders_mac.mm#L431
                CGEventSetDoubleValueField(_mouseEvent, CGEventField.tabletEventTiltY, -_tilt.Value.Y / 90.0);
            }

            if (_rotationDegrees != null)
                CGEventSetDoubleValueField(_mouseEvent, CGEventField.tabletEventRotation, _rotationDegrees.Value);

            // This uses an undocumented flag that tells the system to automatically include the event flags in the event.
            // It's a better approach than fetching the active event flags ourselves, as doing so can introduce a race condition
            // (e.g., if a modifier key is released after we check its status but before the event is posted).
            // However, this flag has not effects for synthetic keyboard events, so we manually set the flags if there are modifiers bindings.

            ApplyEventFlags();
        }

        private void ApplyEventFlags()
        {
            if (_keyboard.getCurrentFlags() != 0)
                CGEventSetFlags(_mouseEvent, _keyboard.getCurrentFlags());
            else
                CGEventSetFlags(_mouseEvent, ~0U);
        }

        private void LogClickJitterIfCompleted()
        {
            if (_clickJitter.ConsumeCompletion() is not { } completion)
                return;
            Log.Write(
                "ClickJitterGate",
                $"gated tap: {completion.DurationMs} ms, max wobble {completion.MaxWobblePx:0.#} px ({completion.MaxWobbleMm:0.##} mm), released by {completion.ReleasedBy}");
        }

        private void PostEvent()
        {
            CGEventPost(CGEventTapLocation.kCGHIDEventTap, _mouseEvent);
            // Fields in a CGEvent are stored in a union determined by the event type,
            // and they cannot be safely reused.
            CFRelease(_mouseEvent);
            _mouseEvent = CGEventCreate(_eventSource);
        }

        ~MacOSVirtualMouse()
        {
            if (_eventSource != IntPtr.Zero)
            {
                CFRelease(_eventSource);
            }
            if (_mouseEvent != IntPtr.Zero)
            {
                CFRelease(_mouseEvent);
            }
        }
    }
}
