using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace OpenTabletArtist.Services;

/// <summary>What the watchdog decided after one sample.</summary>
public enum WatchdogAction { None, Restart, GiveUp, Report }

/// <summary>
/// Decides from CPU and memory samples whether a process has been in sustained trouble (user report
/// 24 Dec 2026: the driver ran at 573% CPU for a long time; decided with Grok Bot, owner: "Decide together
/// and do it"). Only trouble that lasts <see cref="SustainedFor"/> counts, never a brief spike. For the
/// driver it allows <see cref="MaxRestartsPerHour"/> restarts an hour, then gives up once; for the app
/// itself it only reports, once.
/// </summary>
public sealed class UsageWatchdog(double maxCpuPercent, long maxResidentBytes, bool canRestart)
{
    public static readonly TimeSpan SustainedFor = TimeSpan.FromSeconds(60);
    public const int MaxRestartsPerHour = 2;

    private TimeSpan? _lastCpu;
    private DateTime _lastAt;
    private DateTime? _troubleSince;
    private readonly Queue<DateTime> _restarts = new();
    private bool _gaveUp, _reported;

    public double LastCpuPercent { get; private set; }
    public long LastResidentBytes { get; private set; }

    /// <summary>Feed one sample: the process's total CPU time and resident memory at <paramref name="at"/>.</summary>
    public WatchdogAction Sample(DateTime at, TimeSpan cpuTime, long residentBytes)
    {
        LastResidentBytes = residentBytes;
        if (_lastCpu is { } prev && at > _lastAt)
            LastCpuPercent = (cpuTime - prev).TotalMilliseconds / (at - _lastAt).TotalMilliseconds * 100;
        else { _lastCpu = cpuTime; _lastAt = at; return WatchdogAction.None; }
        _lastCpu = cpuTime; _lastAt = at;

        bool trouble = LastCpuPercent > maxCpuPercent || residentBytes > maxResidentBytes;
        if (!trouble) { _troubleSince = null; return WatchdogAction.None; }
        _troubleSince ??= at;
        if (at - _troubleSince < SustainedFor) return WatchdogAction.None;

        _troubleSince = null;   // start counting again after acting
        if (!canRestart)
        {
            if (_reported) return WatchdogAction.None;
            _reported = true;
            return WatchdogAction.Report;
        }
        while (_restarts.Count > 0 && at - _restarts.Peek() > TimeSpan.FromHours(1)) _restarts.Dequeue();
        if (_restarts.Count < MaxRestartsPerHour) { _restarts.Enqueue(at); _lastCpu = null; return WatchdogAction.Restart; }
        if (_gaveUp) return WatchdogAction.None;
        _gaveUp = true;
        return WatchdogAction.GiveUp;
    }

    /// <summary>A new driver process: its CPU time starts again.</summary>
    public void NewProcess() { _lastCpu = null; _troubleSince = null; }
}

/// <summary>
/// Every 10 s: checks this app's own driver (above 150% CPU or 1 GB resident for 60 s: restart, at most
/// twice an hour, then a message) and the app itself (above 150% CPU or 1.5 GB for 60 s: one log line and
/// a message). Never in a test run, never a driver this app did not start. No operating-system limit is
/// used: .NET reserves far more memory than it uses, so such a limit would crash it wrongly.
/// </summary>
public sealed class UsageWatchdogService : IDisposable
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);
    private readonly AppSession _session;
    private readonly UsageWatchdog _driver = new(150, 1L << 30, canRestart: true);
    private readonly UsageWatchdog _app = new(150, 3L << 29, canRestart: false);
    private readonly DispatcherTimer? _timer;
    private int? _driverPid;

    public UsageWatchdogService(AppSession session)
    {
        _session = session;
        if (ScreenMasks.IsTestRun()) return;
        _timer = new DispatcherTimer(Every, DispatcherPriority.Background, (_, _) => _ = TickAsync());
        _timer.Start();
    }

    private async Task TickAsync()
    {
        try
        {
            var now = DateTime.UtcNow;
            using (var me = Process.GetCurrentProcess())
                if (_app.Sample(now, me.TotalProcessorTime, me.WorkingSet64) == WatchdogAction.Report)
                {
                    AppLog.Warn($"Watchdog: this app has used {_app.LastCpuPercent:0}% CPU and {_app.LastResidentBytes >> 20} MB for over a minute.");
                    _session.DaemonOperationError = "Tablet App for Mac is using a lot of CPU or memory. Please send a report (Report a problem) so we can fix it.";
                }

            if (!_session.IsConnected || !_session.IsAppOwnedDaemon || _session.IsDaemonBusy) return;
            if (_session.WatchdogDriverProcessId() is not { } pid) return;
            if (pid != _driverPid) { _driverPid = pid; _driver.NewProcess(); }
            TimeSpan cpu; long rss;
            using (var p = Process.GetProcessById(pid)) { cpu = p.TotalProcessorTime; rss = p.WorkingSet64; }
            switch (_driver.Sample(now, cpu, rss))
            {
                case WatchdogAction.Restart:
                    AppLog.Warn($"Watchdog: the driver (process {pid}) used {_driver.LastCpuPercent:0}% CPU and {_driver.LastResidentBytes >> 20} MB for over a minute: restarting it.");
                    await _session.RestartDaemonCommand.ExecuteAsync(null);
                    break;
                case WatchdogAction.GiveUp:
                    AppLog.Warn($"Watchdog: the driver is again using {_driver.LastCpuPercent:0}% CPU and {_driver.LastResidentBytes >> 20} MB after {UsageWatchdog.MaxRestartsPerHour} restarts this hour: not restarting again.");
                    _session.DaemonOperationError = "The tablet driver keeps using a lot of CPU or memory. Please send a report (Report a problem) so we can fix it.";
                    break;
            }
        }
        catch (Exception ex) { AppLog.Debug("Watchdog: a check was skipped.", ex); }
    }

    public void Dispose() => _timer?.Stop();
}
