using System;
using System.Threading;
using System.Threading.Tasks;
using OpenTabletArtist.Services;
using OtdHealth.Collector;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>User report 24 Dec 2026: the health check asked the driver for its whole log every 30 s,
/// and on a long-running driver those reads piled up (573% CPU). Now once per driver connection.</summary>
public class ConflictCacheTests
{
    [Fact]
    public async Task Several_health_checks_on_one_connection_read_the_log_once()
    {
        var cache = new ConflictCache();
        int calls = 0;
        Func<CancellationToken, Task<ConflictObservation>> read = _ => { calls++; return Task.FromResult(new ConflictObservation(true, false)); };
        for (int i = 0; i < 5; i++)
            Assert.Equal(new ConflictObservation(true, false), await cache.Wrap(read)(CancellationToken.None));
        Assert.Equal(1, calls);

        cache.Reset();   // another driver connection
        await cache.Wrap(read)(CancellationToken.None);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task A_failed_read_is_tried_again_next_time()
    {
        var cache = new ConflictCache();
        int calls = 0;
        Func<CancellationToken, Task<ConflictObservation>> read = _ =>
            ++calls == 1 ? throw new TimeoutException() : Task.FromResult(new ConflictObservation(false, false));
        await Assert.ThrowsAsync<TimeoutException>(() => cache.Wrap(read)(CancellationToken.None));
        Assert.Equal(new ConflictObservation(false, false), await cache.Wrap(read)(CancellationToken.None));
        await cache.Wrap(read)(CancellationToken.None);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task A_result_from_before_a_new_connection_is_not_kept()
    {
        var cache = new ConflictCache();
        var gate = new TaskCompletionSource<ConflictObservation>();
        int calls = 0;
        Func<CancellationToken, Task<ConflictObservation>> slow = _ => { calls++; return gate.Task; };
        var pending = cache.Wrap(slow)(CancellationToken.None);
        cache.Reset();
        gate.SetResult(new ConflictObservation(true, true));
        await pending;
        Func<CancellationToken, Task<ConflictObservation>> fresh = _ => { calls++; return Task.FromResult(new ConflictObservation(false, false)); };
        Assert.Equal(new ConflictObservation(false, false), await cache.Wrap(fresh)(CancellationToken.None));
        Assert.Equal(2, calls);
    }
}
