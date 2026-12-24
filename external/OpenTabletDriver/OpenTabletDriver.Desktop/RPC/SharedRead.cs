using System;
using System.Threading.Tasks;

namespace OpenTabletDriver.Desktop.RPC
{
    /// <summary>
    /// Runs a read at most once at a time: callers that arrive while it runs get the same result.
    /// User report 24 Dec 2026: GetCurrentLog re-parses the whole log file and cannot be cancelled;
    /// on a driver that had run for two days, several of those reads ran at once (573% CPU).
    /// </summary>
    public sealed class SharedRead<T>(Func<T> read)
    {
        private readonly object _lock = new();
        private Task<T>? _running;

        public Task<T> Run()
        {
            lock (_lock)
            {
                if (_running is { IsCompleted: false } running) return running;
                return _running = Task.Run(read);
            }
        }
    }
}
