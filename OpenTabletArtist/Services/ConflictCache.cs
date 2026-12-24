using System;
using System.Threading;
using System.Threading.Tasks;
using OtdHealth.Collector;

namespace OpenTabletArtist.Services;

/// <summary>
/// The health check's "other tablet drivers" answer, read from the driver's log once per driver
/// connection. The driver writes those lines only when it starts, but reading them means the driver
/// re-parses its whole log file. Asked every 30 s, that grew to seconds per read on a driver that had
/// run for two days, and the reads piled up (user report 24 Dec 2026: 573% CPU). Failed reads are not
/// kept, so the next check tries again; live warnings still arrive through DriverConflictMonitor.
/// </summary>
internal sealed class ConflictCache
{
    private readonly object _lock = new();
    private ConflictObservation? _value;
    private int _generation;
    private int _reads;

    /// <summary>How many times the driver's log was actually read (for tests).</summary>
    public int Reads => Volatile.Read(ref _reads);

    /// <summary>A new driver connection: its log has to be read again.</summary>
    public void Reset() { lock (_lock) { _value = null; _generation++; } }

    public Func<CancellationToken, Task<ConflictObservation>> Wrap(Func<CancellationToken, Task<ConflictObservation>> read) => async ct =>
    {
        int generation;
        lock (_lock)
        {
            if (_value is { } kept) return kept;
            generation = _generation;
        }
        Interlocked.Increment(ref _reads);
        var result = await read(ct).ConfigureAwait(false);
        lock (_lock)
            if (generation == _generation) _value = result;   // a reset in the meantime means another driver
        return result;
    };
}
