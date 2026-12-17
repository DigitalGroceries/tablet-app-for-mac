using System.Numerics;
using OpenTabletDriver.Desktop.Interop.Input;
using Xunit;
using Side = OpenTabletDriver.Desktop.Interop.Input.MacOSDockReveal.Side;

namespace OpenTabletDriver.Tests
{
    /// <summary>Tablet App for Mac #338b (Digital Groceries 17 Dec 2026: "Tell the app to disconnect / loose the pen for 1 second when it reaches A";
    /// "Buld 2 version with the 2 different hacks and lets compare them?"): at the hidden Dock's edge, pause the pen's moves (3a) or press
    /// the Dock shortcut (3b), once per arrival.</summary>
    public class MacOSDockRevealTests
    {
        private static readonly MacOSScreenEdge.Rect[] Screens =
        {
            new(new Vector2(0, 0), new Vector2(1728, 1117)),
            new(new Vector2(1728, 0), new Vector2(1600, 1000)),
            new(new Vector2(152, -2160), new Vector2(3840, 2160)),
        };
        private const float Last = 1117 - MacOSScreenEdge.Inset;

        private static MacOSDockReveal Make(DockRevealMode mode, bool hide = true, Side side = Side.Bottom, System.Action? press = null)
            => new(mode, () => (hide, side), press ?? (() => { }));

        [Fact]
        public void Pause_stops_the_moves_for_a_second_after_a_short_lead()
        {
            var r = Make(DockRevealMode.Pause);
            Assert.False(r.Suppress(new Vector2(900, 1000), Screens, 0));      // on its way down
            Assert.False(r.Suppress(new Vector2(900, Last), Screens, 100));    // arrives: the push goes out first
            Assert.False(r.Suppress(new Vector2(901, Last), Screens, 200));
            Assert.True(r.Suppress(new Vector2(902, Last), Screens, 260));     // 160 ms after arriving: paused
            Assert.True(r.Suppress(new Vector2(899, Last), Screens, 1200));
            Assert.False(r.Suppress(new Vector2(900, Last), Screens, 1260));   // 1160 ms: moves again
            Assert.False(r.Suppress(new Vector2(900, Last), Screens, 3000));   // and no second pause while it stays
        }

        [Fact]
        public void Moving_away_from_the_edge_ends_the_pause_at_once_and_a_new_arrival_needs_20_px_away_first()
        {
            var r = Make(DockRevealMode.Pause);
            r.Suppress(new Vector2(900, Last), Screens, 0);
            Assert.True(r.Suppress(new Vector2(900, Last), Screens, 300));
            Assert.False(r.Suppress(new Vector2(900, Last - 5), Screens, 320));   // the pen goes up: moves at once
            Assert.False(r.Suppress(new Vector2(900, Last), Screens, 400));       // back down after only 5 px: no new pause
            Assert.False(r.Suppress(new Vector2(900, Last), Screens, 700));
            Assert.False(r.Suppress(new Vector2(900, 1050), Screens, 800));       // well away
            r.Suppress(new Vector2(900, Last), Screens, 900);                     // a new arrival
            Assert.True(r.Suppress(new Vector2(900, Last), Screens, 1100));
        }

        [Fact]
        public void Shortcut_presses_Control_F3_once_per_arrival_and_never_pauses()
        {
            int pressed = 0;
            var r = Make(DockRevealMode.Shortcut, press: () => pressed++);
            Assert.False(r.Suppress(new Vector2(900, Last), Screens, 0));
            Assert.Equal(0, pressed);
            Assert.False(r.Suppress(new Vector2(900, Last), Screens, 200));
            Assert.Equal(1, pressed);
            Assert.False(r.Suppress(new Vector2(900, Last), Screens, 900));
            Assert.Equal(1, pressed);
            r.Suppress(new Vector2(900, 1050), Screens, 1000);
            r.Suppress(new Vector2(900, Last), Screens, 1100);
            r.Suppress(new Vector2(900, Last), Screens, 1300);
            Assert.Equal(2, pressed);
        }

        [Fact]
        public void Nothing_happens_when_the_Dock_does_not_hide_itself()
        {
            int pressed = 0;
            var p = Make(DockRevealMode.Pause, hide: false);
            var s = Make(DockRevealMode.Shortcut, hide: false, press: () => pressed++);
            foreach (var t in new long[] { 0, 200, 500 })
            {
                Assert.False(p.Suppress(new Vector2(900, Last), Screens, t));
                s.Suppress(new Vector2(900, Last), Screens, t);
            }
            Assert.Equal(0, pressed);
        }

        [Fact]
        public void Only_the_Docks_own_side_and_only_outer_edges()
        {
            // Dock on the right: the bottom does nothing; the right edge of screen 3 (outer) works; the right edge of the main screen
            // beside screen 3 never does.
            var r = Make(DockRevealMode.Pause, side: Side.Right);
            r.Suppress(new Vector2(900, Last), Screens, 0);
            Assert.False(r.Suppress(new Vector2(900, Last), Screens, 300));
            Assert.Equal(float.MaxValue, MacOSDockReveal.DistanceFromOuterEdge(new Vector2(1727.9f, 500), Screens, Side.Right));
            Assert.Equal(0, MacOSDockReveal.DistanceFromOuterEdge(new Vector2(3328 - MacOSScreenEdge.Inset, 500), Screens, Side.Right));
            // the Sony's bottom touches the main screen: never; the bottom of screen 3 has nothing below: yes
            Assert.Equal(float.MaxValue, MacOSDockReveal.DistanceFromOuterEdge(new Vector2(900, -MacOSScreenEdge.Inset), Screens, Side.Bottom));
            Assert.Equal(0, MacOSDockReveal.DistanceFromOuterEdge(new Vector2(2000, 1000 - MacOSScreenEdge.Inset), Screens, Side.Bottom));
        }

        [Fact]
        public void Off_does_nothing()
        {
            var r = Make(DockRevealMode.Off);
            r.Suppress(new Vector2(900, Last), Screens, 0);
            Assert.False(r.Suppress(new Vector2(900, Last), Screens, 300));
        }
    }
}
