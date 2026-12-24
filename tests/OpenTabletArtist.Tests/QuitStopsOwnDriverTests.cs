using System;
using System.Collections.Generic;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using Xunit;
using OtdInterop;
using OtdInterop.Tests;

namespace OpenTabletArtist.Tests;

/// <summary>User report 24 Dec 2026 (macOS): quitting the app never stopped its own driver, because the
/// usual process lookup has nothing on macOS. The driver ran on for 48 h and reached 573% CPU.</summary>
public class QuitStopsOwnDriverTests
{
    private sealed class RecordingLifecycle : IDaemonLifecycleService
    {
        public List<int> Stopped { get; } = new();
        public int StopAllCount { get; private set; }
        public string? ExpectedExePath() => "fake-daemon.exe";
        public bool IsAppManaged(string? path) => path != null;
        public bool HasBundledDaemon() => false;
        public string? FindExe() => "fake-daemon.exe";
        public bool IsRunning() => false;
        public string? Launch(string? executablePath = null) => null;
        public bool Stop(int processId) { Stopped.Add(processId); return true; }
        public void StopAll() => StopAllCount++;
        public string? PathOf(int processId) => null;
        public string? SingleRunningDaemonPath() => null;
    }

    private static AppSession NewSession(RecordingLifecycle lifecycle, FakeDaemonTransport daemon, DaemonOwnership ownership) =>
        new(FakeSession.Over(daemon), lifecycle) { DaemonOperationTimeout = TimeSpan.FromMilliseconds(150), Ownership = ownership };

    [Fact]
    public void Quit_stops_our_own_driver_named_by_the_connection_when_the_usual_lookup_has_nothing()
    {
        var lifecycle = new RecordingLifecycle();
        var daemon = new FakeDaemonTransport { ServerProcessId = null, PeerProcessId = 4242 };
        daemon.Reconnect();
        using var session = NewSession(lifecycle, daemon, DaemonOwnership.Owned);

        var stop = session.PrepareOwnedDaemonStopForSystemQuit();
        Assert.NotNull(stop);
        stop!().GetAwaiter().GetResult();
        Assert.Equal([4242], lifecycle.Stopped);
        Assert.Equal(0, lifecycle.StopAllCount);
    }

    [Fact]
    public void Quit_still_prefers_the_usual_lookup()
    {
        var lifecycle = new RecordingLifecycle();
        var daemon = new FakeDaemonTransport { ServerProcessId = 7, PeerProcessId = 4242 };
        daemon.Reconnect();
        using var session = NewSession(lifecycle, daemon, DaemonOwnership.Owned);

        session.PrepareOwnedDaemonStopForSystemQuit()!().GetAwaiter().GetResult();
        Assert.Equal([7], lifecycle.Stopped);
    }

    [Fact]
    public void Quit_leaves_a_driver_that_is_not_ours_running()
    {
        var lifecycle = new RecordingLifecycle();
        var daemon = new FakeDaemonTransport { ServerProcessId = null, PeerProcessId = 4242 };
        daemon.Reconnect();
        using var session = NewSession(lifecycle, daemon, DaemonOwnership.External);

        Assert.Null(session.PrepareOwnedDaemonStopForSystemQuit());
        Assert.Empty(lifecycle.Stopped);
    }
}
