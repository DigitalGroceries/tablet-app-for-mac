using System;
using System.Numerics;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Dynamics;
using PrecisionModeBinding = OpenTabletArtist.Dynamics.PrecisionModeBinding;   // the plugin side (the app side is Domain.PrecisionModeBinding)
using OpenTabletDriver.Plugin.Tablet;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 23 (a forum user's request passed on by Digital Groceries 21 Dec 2026: precision modes "to change how large the precision mode
/// size is"): while a precision button is on, the pointer moves N times more finely from where it was; Hold and Toggle; several sizes.</summary>
[Collection("PrecisionModeState")]
public class PrecisionModeTests : IDisposable
{
    private sealed class Pen : IAbsolutePositionReport
    {
        public byte[] Raw { get; set; } = Array.Empty<byte>();
        public Vector2 Position { get; set; }
    }

    private readonly PrecisionModeFilter _f = new();
    private Vector2 _out;

    public PrecisionModeTests() { _f.Emit += r => _out = ((IAbsolutePositionReport)r).Position; }
    public void Dispose() { new PrecisionModeBinding { How = "Hold" }.Release(null!, null!); }

    private Vector2 Move(float x, float y) { _f.Consume(new Pen { Position = new Vector2(x, y) }); return _out; }

    [Fact]
    public void The_math_divides_the_movement_from_the_switch_on_spot()
    {
        Assert.Equal(new Vector2(110, 205), PrecisionMath.Apply(new Vector2(100, 200), new Vector2(100, 200), new Vector2(140, 220), 4));
        Assert.Equal(PrecisionMath.MaxFactor, PrecisionMath.ClampFactor(100));
        Assert.Equal(PrecisionMath.DefaultFactor, PrecisionMath.ClampFactor(float.NaN));
    }

    [Fact]
    public void Hold_is_on_only_while_held_and_the_pointer_does_not_jump()
    {
        var b = new PrecisionModeBinding { Factor = 4, How = "Hold" };
        Assert.Equal(new Vector2(1000, 1000), Move(1000, 1000));   // off: untouched
        b.Press(null!, null!);
        Assert.Equal(new Vector2(1000, 1000), Move(1000, 1000));   // switching on does not move the pointer
        Assert.Equal(new Vector2(1100, 1000), Move(1400, 1000));   // 400 of pen = 100 of pointer
        b.Release(null!, null!);
        Assert.Equal(new Vector2(1400, 1000), Move(1400, 1000));   // off again: the pen's own place
    }

    [Fact]
    public void Toggle_stays_on_until_pressed_again_and_two_sizes_work()
    {
        var fine = new PrecisionModeBinding { Factor = 8, How = "Toggle" };
        var coarse = new PrecisionModeBinding { Factor = 2, How = "Toggle" };
        Move(500, 500);
        fine.Press(null!, null!); fine.Release(null!, null!);
        Assert.Equal(new Vector2(500, 500), Move(500, 500));       // precision starts from the next pen report: no jump
        Assert.Equal(new Vector2(550, 500), Move(900, 500));
        coarse.Press(null!, null!); coarse.Release(null!, null!);   // another size: starts from where the pointer is
        Assert.Equal(new Vector2(550, 500), Move(900, 500));
        Assert.Equal(new Vector2(600, 500), Move(1000, 500));
        coarse.Press(null!, null!); coarse.Release(null!, null!);   // same button again: off
        Assert.False(PrecisionModeState.IsOn);
        Assert.Equal(new Vector2(1000, 500), Move(1000, 500));
    }
}
