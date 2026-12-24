using System;
using OpenTabletDriver.Desktop.Interop;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>User report 24 Dec 2026: a busy driver on macOS raised "Sleep detected..." and re-detected
    /// the tablets, which made it busier still.</summary>
    public class SleepDetectorTests
    {
        private static TimeSpan S(double s) => TimeSpan.FromSeconds(s);

        [Theory]
        [InlineData(1, 1, false)]       // normal tick
        [InlineData(12, 12, false)]     // busy driver: the awake clock saw all 12 s, no sleep
        [InlineData(600, 2, true)]      // asleep 10 minutes: the awake clock saw almost none of it
        [InlineData(10, 4, true)]       // short sleep
        [InlineData(10, 6, false)]      // mostly a stall
        public void Mac_and_Linux_tell_a_sleep_from_a_stall(double wall, double awake, bool sleep) =>
            Assert.Equal(sleep, SleepDetector.IsSleep(S(wall), S(awake), isWindows: false));

        [Theory]
        [InlineData(1, 1, false)]
        [InlineData(12, 12, true)]      // unchanged on Windows: wall clock only
        public void Windows_keeps_the_old_rule(double wall, double awake, bool sleep) =>
            Assert.Equal(sleep, SleepDetector.IsSleep(S(wall), S(awake), isWindows: true));
    }
}
