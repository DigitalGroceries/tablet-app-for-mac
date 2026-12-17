using System.Numerics;
using OpenTabletDriver.Desktop.Interop.Input;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>Tablet App for Mac #338 (Jay; reproduced on Digital Groceries' Mac 16 Dec): at an outer screen edge the pen reports a push
    /// outwards, as a mouse does, so the hidden Dock shows.</summary>
    public class MacOSEdgePushTests
    {
        // Digital Groceries' layout: built-in 1728 x 1117 at 0,0; a screen to the right 1600 x 1000 at 1728,0; a TV above at 152,-2160.
        private static readonly MacOSScreenEdge.Rect[] Screens =
        {
            new(new Vector2(0, 0), new Vector2(1728, 1117)),
            new(new Vector2(1728, 0), new Vector2(1600, 1000)),
            new(new Vector2(152, -2160), new Vector2(3840, 2160)),
        };

        private static Vector2 Bottom(float x) => new(x, 1117 - MacOSScreenEdge.Inset);

        [Fact]
        public void Resting_on_the_bottom_edge_pushes_down()
            => Assert.Equal(new Vector2(0, 1), MacOSScreenEdge.EdgePush(Bottom(800), Vector2.Zero, Screens));

        [Fact]
        public void A_real_move_down_at_the_edge_is_kept()
            => Assert.Equal(new Vector2(3, 5), MacOSScreenEdge.EdgePush(Bottom(800), new Vector2(3, 5), Screens));

        [Fact]
        public void Moving_up_from_the_edge_is_not_changed()
            => Assert.Equal(new Vector2(0, -4), MacOSScreenEdge.EdgePush(Bottom(800), new Vector2(0, -4), Screens));

        [Fact]
        public void Away_from_the_edges_nothing_changes()
            => Assert.Equal(Vector2.Zero, MacOSScreenEdge.EdgePush(new Vector2(800, 500), Vector2.Zero, Screens));

        [Fact]
        public void No_push_where_another_screen_continues()
        {
            // the built-in screen's right edge at y 500 runs into the screen on the right: no push sideways
            var p = new Vector2(1728 - MacOSScreenEdge.Inset, 500);
            Assert.Equal(Vector2.Zero, MacOSScreenEdge.EdgePush(p, Vector2.Zero, Screens));
            // its top edge at x 800 runs into the TV above: no push up
            Assert.Equal(Vector2.Zero, MacOSScreenEdge.EdgePush(new Vector2(800, 0), Vector2.Zero, Screens));
        }

        [Fact]
        public void The_left_edge_with_nothing_beyond_pushes_left()
            => Assert.Equal(new Vector2(-1, 0), MacOSScreenEdge.EdgePush(new Vector2(0, 500), Vector2.Zero, Screens));

        [Fact]
        public void No_screens_known_nothing_changes()
            => Assert.Equal(Vector2.Zero, MacOSScreenEdge.EdgePush(Bottom(800), Vector2.Zero, null));
    }
}
