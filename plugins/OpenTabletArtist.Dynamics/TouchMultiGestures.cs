using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenTabletArtist.Dynamics;

/// <summary>What <see cref="TouchMultiGestures"/> asks the Mac to do.</summary>
public abstract record TouchGestureOutput
{
    /// <summary>A trackpad pinch: <paramref name="Phase"/> 1 began, 2 changed, 4 ended; <paramref name="Amount"/> the relative change (0.05 = 5% bigger).</summary>
    public sealed record Magnify(int Phase, double Amount) : TouchGestureOutput;
    /// <summary>A trackpad rotate: <paramref name="Degrees"/> this step, anticlockwise positive (as macOS reports a trackpad rotation).</summary>
    public sealed record Rotate(int Phase, double Degrees) : TouchGestureOutput;
    public sealed record DragDown : TouchGestureOutput;
    /// <summary>Move the held pointer by this many millimetres of finger travel.</summary>
    public sealed record DragMove(Vector2 Mm) : TouchGestureOutput;
    public sealed record DragUp : TouchGestureOutput;
    /// <summary>Press these keys (OTD multi-key text, "Application+Z").</summary>
    public sealed record Keys(string Combo) : TouchGestureOutput;
}

/// <summary>
/// V36 item 22 (Digital Groceries 21 Dec 2026, the Touch tab from the owner's own picture): the gestures beyond one-finger pointing and two-finger
/// scrolling. Two fingers can pinch to zoom or turn to rotate (each only when switched on; until one of them is clearly happening the fingers
/// scroll as before); three fingers drag (3-finger drag on) or swipe left/right (your own gesture's keys); four fingers tapped together run the
/// 4-finger tap's keys. Pure logic: points in millimetres and times in, outputs out; the touch filter posts them.
/// An independent implementation (MockTab, GPL, was read only for which gestures exist and which macOS event fields carry them).
/// </summary>
public sealed class TouchMultiGestures
{
    public bool PinchToZoom { get; set; }
    public bool Rotate { get; set; }
    public bool ThreeFingerDrag { get; set; }
    public string SwipeLeftKeys { get; set; } = "";
    public string SwipeRightKeys { get; set; } = "";
    public string FourTapKeys { get; set; } = "";

    public const double PinchStart = 0.12;          // 12% change of the finger distance starts a pinch
    public const double RotateStartDeg = 12;        // turning the two fingers 12° starts a rotate
    public const float SwipeMinMm = 15;              // a swipe travels at least 15 mm sideways…
    public static readonly TimeSpan SwipeMaxTime = TimeSpan.FromMilliseconds(700);   // …in at most 0.7 s
    public const float TapMaxMoveMm = 4;
    public static readonly TimeSpan TapMaxTime = TimeSpan.FromMilliseconds(350);

    public enum TwoFingerMode { Undecided, Scroll, Pinch, Rotate }

    /// <summary>What two fingers are doing now (the filter scrolls only when this is <see cref="TwoFingerMode.Scroll"/> or, with neither
    /// pinch nor rotate switched on, <see cref="TwoFingerMode.Undecided"/>).</summary>
    public TwoFingerMode TwoFingers { get; private set; }
    public bool Dragging { get; private set; }

    int _maxFingers;
    DateTime _start;
    Vector2 _startCentre, _lastCentre;
    double _d0, _a0, _lastD, _lastA;
    bool _moved;

    /// <summary>True while two fingers should scroll (the filter's own scrolling).</summary>
    public bool TwoFingersScroll => TwoFingers == TwoFingerMode.Scroll || (TwoFingers == TwoFingerMode.Undecided && !PinchToZoom && !Rotate);

    public List<TouchGestureOutput> Touch(IReadOnlyList<Vector2> fingersMm, DateTime now)
    {
        var o = new List<TouchGestureOutput>();
        int n = fingersMm.Count;
        if (n == 0) { End(o, now); return o; }
        var centre = Vector2.Zero; foreach (var f in fingersMm) centre += f; centre /= n;
        if (_maxFingers == 0) { _start = now; _startCentre = centre; _moved = false; }
        if (n != _lastCount)
        {
            // the finger count changed: close what two or three fingers were doing, start fresh for the new count
            CloseTwo(o); CloseDrag(o);
            if (n == 2) { _d0 = _lastD = Vector2.Distance(fingersMm[0], fingersMm[1]); _a0 = _lastA = Angle(fingersMm[0], fingersMm[1]); }
            _lastCentre = centre;
        }
        _maxFingers = Math.Max(_maxFingers, n);
        if ((centre - _startCentre).Length() > TapMaxMoveMm) _moved = true;

        if (n == 2 && (PinchToZoom || Rotate))
        {
            double d = Vector2.Distance(fingersMm[0], fingersMm[1]), a = Angle(fingersMm[0], fingersMm[1]);
            if (TwoFingers == TwoFingerMode.Undecided && _d0 > 0.5)
            {
                if (PinchToZoom && Math.Abs(d - _d0) / _d0 > PinchStart) { TwoFingers = TwoFingerMode.Pinch; o.Add(new TouchGestureOutput.Magnify(1, 0)); _lastD = _d0; }
                else if (Rotate && Math.Abs(Wrap(a - _a0)) > RotateStartDeg) { TwoFingers = TwoFingerMode.Rotate; o.Add(new TouchGestureOutput.Rotate(1, 0)); _lastA = _a0; }
                else if ((centre - _startCentre).Length() > 3) TwoFingers = TwoFingerMode.Scroll;
            }
            if (TwoFingers == TwoFingerMode.Pinch && _lastD > 0.5) o.Add(new TouchGestureOutput.Magnify(2, (d - _lastD) / _lastD));
            if (TwoFingers == TwoFingerMode.Rotate) o.Add(new TouchGestureOutput.Rotate(2, -Wrap(a - _lastA)));   // y grows downward: clockwise on the tablet is negative on the Mac
            _lastD = d; _lastA = a;
        }
        else if (n == 3 && ThreeFingerDrag)
        {
            if (!Dragging && (centre - _startCentre).Length() > 1) { Dragging = true; o.Add(new TouchGestureOutput.DragDown()); }
            if (Dragging && centre != _lastCentre) o.Add(new TouchGestureOutput.DragMove(centre - _lastCentre));
        }
        _lastCentre = centre; _lastCount = n;
        return o;
    }

    int _lastCount;

    /// <summary>The pen arrived or touch was turned off: close everything without running a gesture's keys.</summary>
    public List<TouchGestureOutput> Cancel()
    {
        var o = new List<TouchGestureOutput>();
        CloseTwo(o); CloseDrag(o);
        _maxFingers = 0; _lastCount = 0;
        return o;
    }

    void End(List<TouchGestureOutput> o, DateTime now)
    {
        CloseTwo(o);
        bool wasDragging = Dragging;
        CloseDrag(o);
        var travel = _lastCentre - _startCentre;
        if (_maxFingers == 3 && !ThreeFingerDrag && !wasDragging && now - _start <= SwipeMaxTime
            && Math.Abs(travel.X) >= SwipeMinMm && Math.Abs(travel.X) > 2 * Math.Abs(travel.Y))
        {
            var keys = travel.X < 0 ? SwipeLeftKeys : SwipeRightKeys;
            if (!string.IsNullOrEmpty(keys)) o.Add(new TouchGestureOutput.Keys(keys));
        }
        else if (_maxFingers == 4 && !_moved && now - _start <= TapMaxTime && !string.IsNullOrEmpty(FourTapKeys))
            o.Add(new TouchGestureOutput.Keys(FourTapKeys));
        _maxFingers = 0; _lastCount = 0;
    }

    void CloseTwo(List<TouchGestureOutput> o)
    {
        if (TwoFingers == TwoFingerMode.Pinch) o.Add(new TouchGestureOutput.Magnify(4, 0));
        if (TwoFingers == TwoFingerMode.Rotate) o.Add(new TouchGestureOutput.Rotate(4, 0));
        TwoFingers = TwoFingerMode.Undecided;
    }

    void CloseDrag(List<TouchGestureOutput> o)
    {
        if (Dragging) { Dragging = false; o.Add(new TouchGestureOutput.DragUp()); }
    }

    static double Angle(Vector2 a, Vector2 b) => Math.Atan2(b.Y - a.Y, b.X - a.X) * 180 / Math.PI;
    static double Wrap(double deg) { while (deg > 180) deg -= 360; while (deg < -180) deg += 360; return deg; }
}
