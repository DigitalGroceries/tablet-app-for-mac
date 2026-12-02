using System;
using System.Collections.Generic;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>
    /// Tablet App for Mac (Version 33, TASKS #281; the owner's Intuos4, 2 Dec 2026): after being unplugged and plugged back in, the tablet
    /// missed the single switch into Wacom mode and stayed a plain mouse until the driver was restarted. The switch is now read back
    /// and sent again until it took, at most 5 times, as the Linux Wacom driver does (wacom_set_device_mode).
    /// </summary>
    public class WacomModeSwitchTests
    {
        private static readonly byte[] Mode = { 0x02, 0x02 };

        private sealed class FakeTablet
        {
            public int Ignore;          // how many switches the tablet misses (still starting up)
            public int Sent;
            public byte ModeNow = 0x00; // the plain mouse mode
            public readonly List<int> Pauses = new();
            public bool CanReadBack = true;
            public void Set(byte[] r) { Sent++; if (Sent > Ignore) ModeNow = r[1]; }
            public void Get(byte[] b) { if (!CanReadBack) throw new InvalidOperationException(); b[1] = ModeNow; }
        }

        private static int Run(FakeTablet t, bool verify = true) =>
            InputDevice.SetFeatureChecked(Mode, verify, 9, t.Set, t.Get, t.Pauses.Add, (_, _) => { });

        [Fact]
        public void A_switch_that_takes_is_sent_once()
        {
            var t = new FakeTablet();
            Assert.Equal(1, Run(t));
            Assert.Equal(0x02, t.ModeNow);
            Assert.Empty(t.Pauses);
        }

        [Fact]
        public void A_tablet_still_starting_up_gets_the_switch_again_with_growing_pauses()
        {
            var t = new FakeTablet { Ignore = 2 };
            Assert.Equal(3, Run(t));
            Assert.Equal(0x02, t.ModeNow);
            Assert.Equal(new[] { 100, 200 }, t.Pauses);
        }

        [Fact]
        public void It_gives_up_after_5_tries()
        {
            var t = new FakeTablet { Ignore = 99 };
            Assert.Equal(InputDevice.ModeSwitchTries, Run(t));
            Assert.Equal(5, t.Sent);
            Assert.Equal(new[] { 100, 200, 400, 800 }, t.Pauses);
        }

        [Fact]
        public void A_feature_that_cant_be_read_back_or_isnt_Wacom_is_sent_once_as_before()
        {
            var noRead = new FakeTablet { Ignore = 1, CanReadBack = false };
            Assert.Equal(1, Run(noRead));
            var other = new FakeTablet { Ignore = 1 };
            Assert.Equal(1, Run(other, verify: false));
        }

        [Fact]
        public void The_read_back_must_hold_what_was_sent() =>
            Assert.False(InputDevice.FeatureTook(Mode, new byte[] { 0x02, 0x00, 0, 0 }));
    }
}
