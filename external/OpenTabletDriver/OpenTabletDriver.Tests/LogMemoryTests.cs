using System.Linq;
using OpenTabletDriver.Desktop.RPC;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Logging;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>User report 24 Dec 2026: GetCurrentLog re-parsed the whole log file. Now it answers from
    /// a bounded memory of the log.</summary>
    public class LogMemoryTests
    {
        private static LogMessage L(string text, LogLevel level = LogLevel.Info) => new() { Group = "T", Message = text, Level = level };

        [Fact]
        public void Keeps_the_latest_lines_and_the_earlier_warnings_in_order()
        {
            var mem = new LogMemory(recent: 3, important: 2);
            mem.Add(L("other driver detected", LogLevel.Warning));
            for (int i = 0; i < 10; i++) mem.Add(L("line " + i));
            mem.Add(L("late warning", LogLevel.Warning));
            Assert.Equal(new[] { "other driver detected", "line 8", "line 9", "late warning" }, mem.Snapshot().Select(m => m.Message));
        }

        [Fact]
        public void Stays_bounded_however_much_is_written()
        {
            var mem = new LogMemory(recent: 100, important: 10);
            for (int i = 0; i < 100_000; i++) mem.Add(L("x" + i, i % 2 == 0 ? LogLevel.Warning : LogLevel.Debug));
            Assert.True(mem.Snapshot().Count <= 110);
            Assert.Equal("x99999", mem.Snapshot().Last().Message);
        }
    }
}
