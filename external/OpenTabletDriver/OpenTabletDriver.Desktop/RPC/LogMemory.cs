using System.Collections.Generic;
using System.Linq;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Logging;

namespace OpenTabletDriver.Desktop.RPC
{
    /// <summary>
    /// The driver's recent log, kept in memory, so GetCurrentLog never re-reads the log file. Keeps the
    /// last <see cref="Recent"/> lines, plus up to <see cref="Important"/> Warning-or-worse lines from
    /// further back (the "other driver detected" lines are written when the driver starts and must not
    /// drop out). Both are bounded. User report 24 Dec 2026: whole-file reads of a two-day log took
    /// seconds each and piled up (573% CPU).
    /// </summary>
    public sealed class LogMemory(int recent = 5000, int important = 1000)
    {
        private readonly object _lock = new();
        private readonly Queue<(long Seq, LogMessage Line)> _recent = new();
        private readonly Queue<(long Seq, LogMessage Line)> _important = new();
        private long _seq;

        public int Recent => recent;
        public int Important => important;

        public void Add(LogMessage line)
        {
            lock (_lock)
            {
                var item = (++_seq, line);
                _recent.Enqueue(item);
                if (_recent.Count > recent) _recent.Dequeue();
                if (line.Level >= LogLevel.Warning)
                {
                    _important.Enqueue(item);
                    if (_important.Count > important) _important.Dequeue();
                }
            }
        }

        /// <summary>Oldest first: the earlier important lines, then the recent ones.</summary>
        public List<LogMessage> Snapshot()
        {
            lock (_lock)
            {
                long firstRecent = _recent.Count > 0 ? _recent.Peek().Seq : long.MaxValue;
                return _important.Where(i => i.Seq < firstRecent).Concat(_recent).Select(i => i.Line).ToList();
            }
        }
    }
}
