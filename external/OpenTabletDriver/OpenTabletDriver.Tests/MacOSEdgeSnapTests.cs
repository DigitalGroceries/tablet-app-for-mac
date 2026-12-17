using System.Numerics;
using OpenTabletDriver.Desktop.Interop.Input;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>Tablet App for Mac #338c (Digital Groceries 17 Dec 2026: "always over size the mapping a bit as insurance that all hot corners
    /// and docks (vertical or horizontal) are reached"): a position within 1 px of an OUTER screen edge is put onto it; a stretch shared
    /// with a neighbouring screen never snaps; everything else is unchanged.</summary>
    public class MacOSEdgeSnapTests
    {
        // Digital Groceries' layout: built-in 1728 x 1117 at 0,0; a screen to the right 1600 x 1000 at 1728,0; a TV above at 152,-2160.
        private static readonly MacOSScreenEdge.Rect[] Screens =
        {
            new(new Vector2(0, 0), new Vector2(1728, 1117)),
            new(new Vector2(1728, 0), new Vector2(1600, 1000)),
            new(new Vector2(152, -2160), new Vector2(3840, 2160)),
        };

        private const float Last = 1117 - MacOSScreenEdge.Inset;

        [Fact]
        public void The_pens_last_row_lands_on_the_bottom_line()
        {
            // the PTK-440's last unit: 19684 of 19685 over a 3277 px tall area, 2160 px of it above the main screen
            float y = 19684f / 19685f * 3277f - 2160f;   // 1116.83
            Assert.Equal(new Vector2(900, Last), MacOSScreenEdge.SnapToOuterEdge(new Vector2(900, y), Screens));
        }

        [Fact]
        public void The_top_shared_with_the_TV_never_snaps()
            => Assert.Equal(new Vector2(900, 0.4f), MacOSScreenEdge.SnapToOuterEdge(new Vector2(900, 0.4f), Screens));

        [Fact]
        public void The_top_left_where_no_TV_is_above_snaps()
            => Assert.Equal(new Vector2(100, 0), MacOSScreenEdge.SnapToOuterEdge(new Vector2(100, 0.4f), Screens));

        [Fact]
        public void The_right_edge_beside_the_second_screen_never_snaps()
            => Assert.Equal(new Vector2(1727.5f, 500), MacOSScreenEdge.SnapToOuterEdge(new Vector2(1727.5f, 500), Screens));

        [Fact]
        public void The_right_edge_below_the_second_screen_snaps()
            => Assert.Equal(new Vector2(1728 - MacOSScreenEdge.Inset, 1050), MacOSScreenEdge.SnapToOuterEdge(new Vector2(1727.5f, 1050), Screens));

        [Fact]
        public void The_bottom_left_corner_gets_both()
            => Assert.Equal(new Vector2(0, Last), MacOSScreenEdge.SnapToOuterEdge(new Vector2(0.6f, 1116.4f), Screens));

        [Fact]
        public void Away_from_the_edges_nothing_changes()
        {
            Assert.Equal(new Vector2(864, 558.5f), MacOSScreenEdge.SnapToOuterEdge(new Vector2(864, 558.5f), Screens));
            Assert.Equal(new Vector2(900, 1115.9f), MacOSScreenEdge.SnapToOuterEdge(new Vector2(900, 1115.9f), Screens));   // more than 1 px away
        }

        [Fact]
        public void No_displays_known_changes_nothing()
            => Assert.Equal(new Vector2(5, 1116.9f), MacOSScreenEdge.SnapToOuterEdge(new Vector2(5, 1116.9f), null));
    }
}
