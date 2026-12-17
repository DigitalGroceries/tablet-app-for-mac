using System.Collections.Generic;
using OpenTabletArtist.Dynamics;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V35 #338 (Jay: touch never showed the hidden Dock; OpenGrok's review 17 Dec): a touch move past every screen stops on the
/// last pixel of the screen it started on; moves between screens are left alone.</summary>
public class TouchKeepOnScreenTests
{
    // Digital Groceries' layout: built-in at 0,0; a screen to the right; a TV above.
    private static readonly List<(double X, double Y, double W, double H)> Screens =
        new() { (0, 0, 1728, 1117), (1728, 0, 1600, 1000), (152, -2160, 3840, 2160) };

    [Fact]
    public void Past_the_bottom_stops_on_the_last_row()
        => Assert.Equal((800d, 1117 - 1.0 / 64), TouchTrackpadMath.KeepOnScreen((800, 1110), (800, 1130), Screens));

    [Fact]
    public void Onto_another_screen_is_left_alone()
        => Assert.Equal((1800d, 500d), TouchTrackpadMath.KeepOnScreen((1720, 500), (1800, 500), Screens));

    [Fact]
    public void Inside_the_screen_is_left_alone()
        => Assert.Equal((10d, 10d), TouchTrackpadMath.KeepOnScreen((0, 0), (10, 10), Screens));

    [Fact]
    public void No_screens_known_is_left_alone()
        => Assert.Equal((5d, 5000d), TouchTrackpadMath.KeepOnScreen((5, 5), (5, 5000), new List<(double, double, double, double)>()));
}
