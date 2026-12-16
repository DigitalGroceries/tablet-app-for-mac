using System.Collections.Generic;
using System.Numerics;
using OpenTabletArtist.Dynamics;
using OpenTabletDriver.Plugin.Platform.Pointer;
using OpenTabletDriver.Plugin.Tablet;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>TASKS #341 (jhalmos, Reddit ~13 Dec 2026, Version 34, PTH-660): "I'm somehow selecting something and opening it
/// up in the same or another window ... when I'm scrolling with the bottom button held down". Version 34 scrolls only while
/// the tip touches, so a user lets go of the button with the tip still on the tablet. The pen then counted as a click at
/// the pen's real position, which had moved during the scroll: a click on whatever was there (a gallery image, a link).
/// Like Wacom's Pan/Scroll, the tip must stay up until it is lifted once.</summary>
public class PenScrollReleaseTests
{
    sealed class FakeScroll : IMouseScrollHandler
    {
        public readonly List<int> Vertical = new();
        public void ScrollVertically(int amount) => Vertical.Add(amount);
        public void ScrollHorizontally(int amount) { }
    }

    static (PenScrollFilter Filter, PenScrollBinding Binding, List<IDeviceReport> Out) Make()
    {
        var f = new PenScrollFilter();
        var outs = new List<IDeviceReport>();
        f.Emit += r => outs.Add(r);
        return (f, new PenScrollBinding { Pointer = new FakeScroll() }, outs);
    }

    static ITabletReport Pen(float x, float y, uint pressure) =>
        new TabletReport { Position = new Vector2(x, y), Pressure = pressure, PenButtons = new[] { false, true }, Raw = new byte[10] };

    static ITabletReport Send(PenScrollFilter f, List<IDeviceReport> outs, ITabletReport r)
    {
        f.Consume(r);
        return (ITabletReport)outs[^1];
    }

    [Fact]
    public void Letting_go_of_the_scroll_button_with_the_tip_down_does_not_click()
    {
        var (f, b, outs) = Make();
        Send(f, outs, Pen(100, 100, 0));                      // hovering
        b.Press(null!, null!);
        Assert.Equal(0u, Send(f, outs, Pen(100, 100, 600)).Pressure);   // tip down: scrolling, no click
        Assert.Equal(0u, Send(f, outs, Pen(100, 900, 600)).Pressure);
        b.Release(null!, null!);                              // button let go, tip still on the tablet
        var after = Send(f, outs, Pen(100, 950, 600));
        Assert.Equal(0u, after.Pressure);                     // still no click
        Assert.Equal(0u, Send(f, outs, Pen(100, 960, 400)).Pressure);
    }

    [Fact]
    public void After_lifting_the_tip_the_pen_clicks_and_draws_again()
    {
        var (f, b, outs) = Make();
        Send(f, outs, Pen(100, 100, 0));
        b.Press(null!, null!);
        Send(f, outs, Pen(100, 100, 600));
        b.Release(null!, null!);
        Send(f, outs, Pen(100, 120, 600));
        Send(f, outs, Pen(100, 120, 0));                      // lifted once
        var touch = Send(f, outs, Pen(300, 300, 700));
        Assert.Equal(700u, touch.Pressure);
        Assert.Equal(new Vector2(300, 300), touch.Position);
    }

    [Fact]
    public void Letting_go_in_the_air_changes_nothing()
    {
        var (f, b, outs) = Make();
        Send(f, outs, Pen(100, 100, 0));
        b.Press(null!, null!);
        Send(f, outs, Pen(100, 100, 600));
        Send(f, outs, Pen(100, 200, 0));                      // tip lifted while the button is still held
        b.Release(null!, null!);
        Assert.Equal(500u, Send(f, outs, Pen(150, 150, 500)).Pressure);
    }

    [Fact]
    public void Leaving_the_tablet_ends_the_wait_for_a_lift()
    {
        var (f, b, outs) = Make();
        Send(f, outs, Pen(100, 100, 0));
        b.Press(null!, null!);
        Send(f, outs, Pen(100, 100, 600));
        b.Release(null!, null!);
        Send(f, outs, Pen(100, 110, 600));
        f.Consume(new OutOfRangeReport(new byte[10]));
        Assert.Equal(650u, Send(f, outs, Pen(200, 200, 650)).Pressure);
    }

    [Fact]
    public void Pen_zoom_also_keeps_the_tip_up_after_its_button_is_let_go()
    {
        var f = new PenZoomFilter();
        var outs = new List<IDeviceReport>();
        f.Emit += r => outs.Add(r);
        var b = new PenZoomBinding { Pointer = new FakeScroll() };
        f.Consume(Pen(100, 100, 0));
        b.Press(null!, null!);
        f.Consume(Pen(100, 100, 600));
        b.Release(null!, null!);
        f.Consume(Pen(100, 300, 600));
        Assert.Equal(0u, ((ITabletReport)outs[^1]).Pressure);
        f.Consume(Pen(100, 300, 0));
        f.Consume(Pen(120, 300, 300));
        Assert.Equal(300u, ((ITabletReport)outs[^1]).Pressure);
    }
}
