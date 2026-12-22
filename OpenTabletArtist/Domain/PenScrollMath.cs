using System;
using System.Numerics;

namespace OpenTabletArtist.Domain;

/// <summary>Which way a pen scroll may move the page.</summary>
public enum PenScrollAxes
{
    Both,
    Vertical,
    Horizontal,
    /// <summary>V36 item 45: not a scroll; a sideways pen swipe goes back or forward (see <see cref="PenScrollMath.Swipe"/>).</summary>
    Swipe,
}

/// <summary>
/// Pen scroll ("mouse wheel" on a pen button, like Wacom's Pan/Scroll): turns pen movement in millimetres
/// into OpenTabletDriver scroll amounts. Shared by the plugin (linked) and the app's tests, so the feel is
/// defined in one place. Works in millimetres, so every tablet scrolls the same distance for the same hand
/// movement whatever its resolution.
///
/// <para>OTD's scroll convention: a negative amount scrolls up / left, a positive one down / right
/// (see OTD's MouseScrollBinding). By default the page follows the pen, as if you grabbed it.</para>
/// </summary>
public static class PenScrollMath
{
    /// <summary>The app's one Speed scale: 1–100, higher = faster.</summary>
    public const int MinSpeed = 1, MaxSpeed = 100, DefaultSpeed = 50;

    /// <summary>Scroll pixels per millimetre of pen travel at Speed 1. Speed 50 = 20 px per mm.</summary>
    public const float PixelsPerMmPerSpeed = 0.4f;

    /// <summary>Pen movement below this (mm) is ignored as hand jitter while the button is first held.</summary>
    public const float StartDeadZoneMm = 0.5f;

    /// <summary>V34 (#329): true while the pen tip touches the tablet, the only time a held scroll button
    /// moves the page (as Wacom's Pan/Scroll). In the air the pen can move back to grab a new point.</summary>
    public static bool Grabs(uint pressure) => pressure > 0;

    // V36 item 45 (Reddit user Brilliant-Tie-1856 via Digital Groceries, 22 Dec 2026: "long press button 1 and then have an option to swipe left
    // and right to go forwards and backwards"; design agreed by OpenClaude and Grok Bot as Digital Groceries asked: "Ask Grok and decide together").
    /// <summary>How far the pen must move sideways for one Back / Forward (mm).</summary>
    public const float SwipeMm = 15f;
    /// <summary>Keys sent: Back = Cmd+[ and Forward = Cmd+] (Safari, Chrome, Firefox and Finder all follow them; mouse buttons 4/5 do not in
    /// Safari and Finder).</summary>
    public const string SwipeBackKeys = "Application+LeftBracket", SwipeForwardKeys = "Application+RightBracket";

    /// <summary>-1 = back (pen moved left), +1 = forward (right), 0 = not a swipe yet: at least <see cref="SwipeMm"/> sideways and mostly
    /// sideways (|dx| at least 1.5 × |dy|). <paramref name="travelMm"/> is the pen's travel since the button was pressed, already turned to the
    /// screen's direction.</summary>
    public static int Swipe(Vector2 travelMm) =>
        Math.Abs(travelMm.X) >= SwipeMm && Math.Abs(travelMm.X) >= 1.5f * Math.Abs(travelMm.Y) ? Math.Sign(travelMm.X) : 0;

    public static float PixelsPerMm(int speed) => Math.Clamp(speed, MinSpeed, MaxSpeed) * PixelsPerMmPerSpeed;

    /// <summary>Millimetres per tablet unit on each axis, or null when the digitizer size is unknown.</summary>
    public static Vector2? MmPerUnit(float widthMm, float heightMm, float maxX, float maxY)
    {
        if (widthMm <= 0 || heightMm <= 0 || maxX <= 0 || maxY <= 0) return null;
        return new Vector2(widthMm / maxX, heightMm / maxY);
    }

    public static PenScrollAxes ParseAxes(string? value) =>
        Enum.TryParse<PenScrollAxes>(value, true, out var a) ? a : PenScrollAxes.Both;


    /// <summary>V34 (Japanese user's report, 9 Dec 2026: tablet turned to 270° on the Mapping page, and "Move pen to scroll"
    /// scrolled sideways for an up-down pen move): the pen's movement on the tablet turned the same way the Mapping rotation
    /// turns the cursor (OpenTabletDriver: CreateRotation(-rotation)), so up on the turned tablet scrolls up.</summary>
    public static Vector2 FollowRotation(Vector2 delta, float rotationDegrees)
    {
        float r = ((rotationDegrees % 360f) + 360f) % 360f;
        if (r == 0f) return delta;
        return Vector2.TransformNormal(delta, Matrix3x2.CreateRotation((float)(-r * Math.PI / 180)));
    }
    /// <summary>
    /// The whole scroll amounts to send for a pen movement of <paramref name="deltaMm"/>, carrying the
    /// fractional rest in <paramref name="remainder"/> so slow movement and low speeds still scroll.
    /// </summary>
    /// <param name="invert">False: the page follows the pen (drag). True: the classic wheel direction.</param>
    public static (int Vertical, int Horizontal) Step(
        Vector2 deltaMm, int speed, PenScrollAxes axes, bool invert, ref Vector2 remainder)
    {
        if (axes == PenScrollAxes.Vertical) deltaMm.X = 0;
        if (axes == PenScrollAxes.Horizontal) deltaMm.Y = 0;

        float k = PixelsPerMm(speed) * (invert ? 1f : -1f);
        var want = remainder + deltaMm * k;
        int v = (int)want.Y;   // truncates toward zero for both signs
        int h = (int)want.X;
        remainder = new Vector2(want.X - h, want.Y - v);
        return (v, h);
    }
}
