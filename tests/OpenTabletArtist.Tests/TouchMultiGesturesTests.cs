using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using OpenTabletArtist.Dynamics;
using Xunit;
using G = OpenTabletArtist.Dynamics.TouchGestureOutput;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 22 (Digital Groceries 21 Dec 2026, the Touch tab from the owner's own picture): pinch, rotate, 3-finger drag, 3-finger swipes and the
/// 4-finger tap, checked with made-up finger reports (in millimetres) because no touch tablet is at hand; the real check comes from a tester's tablet.</summary>
public class TouchMultiGesturesTests
{
    static readonly DateTime T0 = new(2026, 12, 22, 21, 0, 0, DateTimeKind.Utc);
    static DateTime Ms(int ms) => T0.AddMilliseconds(ms);
    static List<Vector2> F(params (float x, float y)[] p) => p.Select(q => new Vector2(q.x, q.y)).ToList();

    static List<G> Run(TouchMultiGestures g, params (int ms, List<Vector2> fingers)[] steps)
    {
        var o = new List<G>();
        foreach (var (ms, f) in steps) o.AddRange(g.Touch(f, Ms(ms)));
        return o;
    }

    [Fact]
    public void Two_fingers_moving_apart_pinch_to_zoom_in_and_end_on_lift()
    {
        var g = new TouchMultiGestures { PinchToZoom = true };
        var o = Run(g, (0, F((40, 50), (60, 50))), (30, F((35, 50), (65, 50))), (60, F((30, 50), (70, 50))), (90, new()));
        Assert.IsType<G.Magnify>(o.First()); Assert.Equal(1, ((G.Magnify)o.First()).Phase);
        var changed = o.OfType<G.Magnify>().Where(m => m.Phase == 2).ToList();
        Assert.NotEmpty(changed);
        Assert.All(changed, m => Assert.True(m.Amount > 0, "fingers apart = zoom in"));
        Assert.Equal(4, ((G.Magnify)o.Last()).Phase);
        Assert.False(g.TwoFingersScroll || false && g.TwoFingers == TouchMultiGestures.TwoFingerMode.Pinch);
    }

    [Fact]
    public void With_pinch_off_two_fingers_moving_apart_do_not_zoom()
    {
        var g = new TouchMultiGestures();
        Assert.Empty(Run(g, (0, F((40, 50), (60, 50))), (30, F((30, 50), (70, 50))), (60, new())));
        Assert.True(g.TwoFingersScroll);
    }

    [Fact]
    public void Two_fingers_turning_rotate()
    {
        var g = new TouchMultiGestures { Rotate = true };
        // turn about the middle by ~25° clockwise on the tablet (y grows downward)
        var o = Run(g, (0, F((40, 50), (60, 50))), (30, F((40.6f, 45.8f), (59.4f, 54.2f))), (60, F((41, 45), (59, 55))), (90, new()));
        Assert.Contains(o, x => x is G.Rotate { Phase: 1 });
        var turns = o.OfType<G.Rotate>().Where(r => r.Phase == 2).ToList();
        Assert.NotEmpty(turns);
        Assert.All(turns, r => Assert.True(r.Degrees <= 0, "clockwise on the tablet = negative rotation on the Mac"));
        Assert.Contains(o, x => x is G.Rotate { Phase: 4 });
    }

    [Fact]
    public void Two_fingers_sliding_together_scroll_even_with_pinch_and_rotate_on()
    {
        var g = new TouchMultiGestures { PinchToZoom = true, Rotate = true };
        Assert.Empty(Run(g, (0, F((40, 50), (60, 50))), (30, F((40, 55), (60, 55)))));
        Assert.True(g.TwoFingersScroll);
    }

    [Fact]
    public void Three_finger_drag_holds_the_button_moves_and_lets_go()
    {
        var g = new TouchMultiGestures { ThreeFingerDrag = true };
        var o = Run(g, (0, F((40, 50), (50, 50), (60, 50))), (30, F((45, 52), (55, 52), (65, 52))), (60, F((50, 54), (60, 54), (70, 54))), (90, new()));
        Assert.IsType<G.DragDown>(o.First());
        Assert.True(o.OfType<G.DragMove>().Sum(m => m.Mm.X) > 9);
        Assert.IsType<G.DragUp>(o.Last());
        Assert.False(g.Dragging);
    }

    [Fact]
    public void A_quick_three_finger_swipe_runs_its_keys_left_and_right()
    {
        var g = new TouchMultiGestures { SwipeLeftKeys = "Application+Z", SwipeRightKeys = "Application+Shift+Z" };
        var left = Run(g, (0, F((60, 50), (70, 50), (80, 50))), (100, F((45, 51), (55, 51), (65, 51))), (200, F((35, 51), (45, 51), (55, 51))), (250, new()));
        Assert.Equal(new G[] { new G.Keys("Application+Z") }, left);
        var right = Run(g, (1000, F((30, 50), (40, 50), (50, 50))), (1150, F((55, 50), (65, 50), (75, 50))), (1200, new()));
        Assert.Equal(new G[] { new G.Keys("Application+Shift+Z") }, right);
    }

    [Fact]
    public void A_slow_or_short_three_finger_move_is_not_a_swipe_and_drag_on_means_no_swipe()
    {
        var g = new TouchMultiGestures { SwipeLeftKeys = "Application+Z" };
        Assert.Empty(Run(g, (0, F((60, 50), (70, 50), (80, 50))), (900, F((35, 50), (45, 50), (55, 50))), (950, new())));   // too slow
        Assert.Empty(Run(g, (2000, F((60, 50), (70, 50), (80, 50))), (2100, F((55, 50), (65, 50), (75, 50))), (2150, new())));   // too short
        var drag = new TouchMultiGestures { ThreeFingerDrag = true, SwipeLeftKeys = "Application+Z" };
        var o = Run(drag, (0, F((60, 50), (70, 50), (80, 50))), (100, F((35, 50), (45, 50), (55, 50))), (150, new()));
        Assert.DoesNotContain(o, x => x is G.Keys);
    }

    [Fact]
    public void A_four_finger_tap_runs_its_keys_but_a_four_finger_slide_does_not()
    {
        var g = new TouchMultiGestures { FourTapKeys = "F11" };
        Assert.Equal(new G[] { new G.Keys("F11") },
            Run(g, (0, F((40, 50), (50, 50), (60, 50), (70, 50))), (120, F((40, 50), (50, 50), (60, 50), (70, 50))), (200, new())));
        Assert.Empty(Run(g, (1000, F((40, 50), (50, 50), (60, 50), (70, 50))), (1100, F((50, 50), (60, 50), (70, 50), (80, 50))), (1200, new())));
    }

    [Fact]
    public void The_pen_arriving_closes_a_pinch_and_a_drag_without_keys()
    {
        var g = new TouchMultiGestures { PinchToZoom = true };
        Run(g, (0, F((40, 50), (60, 50))), (30, F((30, 50), (70, 50))));
        Assert.Equal(new G[] { new G.Magnify(4, 0) }, g.Cancel());
        var d = new TouchMultiGestures { ThreeFingerDrag = true };
        Run(d, (0, F((40, 50), (50, 50), (60, 50))), (30, F((45, 50), (55, 50), (65, 50))));
        Assert.Equal(new G[] { new G.DragUp() }, d.Cancel());
    }
}
