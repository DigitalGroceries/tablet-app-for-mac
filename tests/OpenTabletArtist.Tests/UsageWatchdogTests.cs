using System;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>CPU/memory watchdog (user report 24 Dec 2026: driver at 573% CPU; decided with Grok Bot).</summary>
public class UsageWatchdogTests
{
    private static readonly DateTime T0 = new(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc);

    /// <summary>Feeds samples every 10 s at the given CPU % and memory; returns the actions.</summary>
    private static System.Collections.Generic.List<WatchdogAction> Run(UsageWatchdog w, ref DateTime at, ref TimeSpan cpu, int samples, double percent, long rss)
    {
        var actions = new System.Collections.Generic.List<WatchdogAction>();
        for (int i = 0; i < samples; i++)
        {
            at += TimeSpan.FromSeconds(10);
            cpu += TimeSpan.FromSeconds(10 * percent / 100);
            actions.Add(w.Sample(at, cpu, rss));
        }
        return actions;
    }

    [Fact]
    public void Short_spikes_never_count()
    {
        var w = new UsageWatchdog(150, 1L << 30, canRestart: true);
        var at = T0; var cpu = TimeSpan.Zero;
        w.Sample(at, cpu, 100 << 20);
        for (int round = 0; round < 30; round++)
        {
            Assert.All(Run(w, ref at, ref cpu, 5, 400, 100 << 20), a => Assert.Equal(WatchdogAction.None, a));   // 50 s busy
            Assert.All(Run(w, ref at, ref cpu, 1, 20, 100 << 20), a => Assert.Equal(WatchdogAction.None, a));    // then calm
        }
    }

    [Fact]
    public void Sustained_cpu_restarts_at_most_twice_an_hour_then_gives_up_once()
    {
        var w = new UsageWatchdog(150, 1L << 30, canRestart: true);
        var at = T0; var cpu = TimeSpan.Zero;
        w.Sample(at, cpu, 100 << 20);
        var all = Run(w, ref at, ref cpu, 60, 573, 100 << 20);   // 10 minutes at Mark's 573%
        Assert.Equal(2, all.FindAll(a => a == WatchdogAction.Restart).Count);
        Assert.Equal(1, all.FindAll(a => a == WatchdogAction.GiveUp).Count);
        Assert.True(all.IndexOf(WatchdogAction.Restart) <= 7);      // first restart within about a minute
    }

    [Fact]
    public void Sustained_memory_counts_too_and_a_calm_driver_never_does()
    {
        var w = new UsageWatchdog(150, 1L << 30, canRestart: true);
        var at = T0; var cpu = TimeSpan.Zero;
        w.Sample(at, cpu, 100 << 20);
        Assert.All(Run(w, ref at, ref cpu, 360, 60, 300L << 20), a => Assert.Equal(WatchdogAction.None, a));  // 1 h of normal drawing
        Assert.Contains(WatchdogAction.Restart, Run(w, ref at, ref cpu, 8, 10, 2L << 30));
    }

    [Fact]
    public void The_app_itself_is_only_reported_once()
    {
        var w = new UsageWatchdog(150, 3L << 29, canRestart: false);
        var at = T0; var cpu = TimeSpan.Zero;
        w.Sample(at, cpu, 100 << 20);
        var all = Run(w, ref at, ref cpu, 60, 300, 100 << 20);
        Assert.Equal(1, all.FindAll(a => a == WatchdogAction.Report).Count);
        Assert.DoesNotContain(WatchdogAction.Restart, all);
    }
}
