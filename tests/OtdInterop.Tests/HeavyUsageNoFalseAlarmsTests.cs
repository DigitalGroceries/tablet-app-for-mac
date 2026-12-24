using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using Newtonsoft.Json.Linq;
using OpenTabletDriver.Desktop.Interop;
using OpenTabletDriver.Desktop.RPC;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Logging;
using Xunit;

namespace OtdInterop.Tests;

/// <summary>
/// The owner, 24 Dec 2026: "When its ready, test the app under heavy usage to see if no false alarms are
/// triggered after these new updates." A driver host with the new limits (private pipe, never the real
/// driver), the app's real client, fast pen reports, a log flood and a health-check connection every
/// half second; once with the Mac otherwise calm, once with every core but one kept busy. No false
/// alarm may fire: the app is never cut off, no health check is turned away, no "Sleep detected", and
/// the CPU/memory watchdog's rule stays quiet. Then the real faults must still be caught.
/// OTA_HEAVY_SECONDS sets each phase's length (default 20 s).
/// </summary>
[Collection("HeavyUsage")]
public class HeavyUsageNoFalseAlarmsTests
{
    public sealed class FakeDriver
    {
        public event EventHandler<LogMessage>? Message;
        public event EventHandler<JObject>? DeviceReport;
        public void Raise(LogMessage m) => Message?.Invoke(this, m);
        public void Report(JObject r) => DeviceReport?.Invoke(this, r);
        public void SetTabletDebug(bool enabled) { }
        public Task<JArray> GetTablets() => Task.FromResult(new JArray());
        public Task<List<LogMessage>> GetCurrentLog() => Task.FromResult(new List<LogMessage> { new() { Group = "T", Message = "start" } });
    }

    private sealed record Result(int AppDrops, int HostCloses, int HealthFailures, int HealthChecks, long PenReportsReceived, int SleepAlarms, double MaxCpuPercent, long MaxResidentMB);

    private static int Seconds => int.TryParse(Environment.GetEnvironmentVariable("OTA_HEAVY_SECONDS"), out var s) ? s : 20;

    private static async Task<Result> RunPhaseAsync(bool burnCpu, int seconds, Action<string> say)
    {
        var name = $"ota-heavy-{Guid.NewGuid():N}";
        var driver = new FakeDriver();
        var host = new RpcHost<FakeDriver>(name, ["DeviceReport"]);
        int hostCloses = 0;
        var closeLines = new ConcurrentQueue<string>();
        host.LimitHit += why => { Interlocked.Increment(ref hostCloses); closeLines.Enqueue(why); };   // this host only
        using var stop = new CancellationTokenSource();
        var client = new DaemonClient(NullOtdLog.Instance, name);
        int drops = 0, healthFailures = 0, healthChecks = 0, sleepAlarms = 0;
        long penReceived = 0;
        double maxCpu = 0; long maxRss = 0;
        var tasks = new List<Task>();
        try
        {
            _ = Task.Run(() => host.Run(driver, stop.Token));
            client.Disconnected += () => Interlocked.Increment(ref drops);
            client.DeviceReport += _ => { Interlocked.Increment(ref penReceived); Thread.SpinWait(2000); };   // the app does a little work per report
            _ = client.ConnectAsync(stop.Token);
            for (int i = 0; i < 200 && ((IDaemonSettingsChannel)client).Incarnation == 0; i++) await Task.Delay(25);
            Assert.NotEqual(0, ((IDaemonSettingsChannel)client).Incarnation);
            drops = 0;
            await client.SetTabletDebugAsync(true);

            if (burnCpu)
                for (int c = 0; c < Math.Max(1, Environment.ProcessorCount - 1); c++)
                    tasks.Add(Task.Factory.StartNew(() => { while (!stop.IsCancellationRequested) Thread.SpinWait(10_000); }, TaskCreationOptions.LongRunning));

            // Pen reports at about 1,000 a second (a fast pen is 200-500).
            tasks.Add(Task.Factory.StartNew(() =>
            {
                var sw = Stopwatch.StartNew(); long sent = 0;
                while (!stop.IsCancellationRequested)
                {
                    driver.Report(new JObject { ["X"] = sent, ["Y"] = sent * 2, ["Pressure"] = 512, ["Raw"] = new string('a', 120) });
                    sent++;
                    while (sent > sw.ElapsedMilliseconds && !stop.IsCancellationRequested) Thread.SpinWait(50);
                }
            }, TaskCreationOptions.LongRunning));
            // A log flood: 200 lines a second.
            tasks.Add(Task.Run(async () =>
            {
                int n = 0;
                while (!stop.IsCancellationRequested) { driver.Raise(new LogMessage { Group = "Flood", Message = "line " + n++ + new string('x', 200) }); await Task.Delay(5); }
            }));
            // A health check (a short connection that reads the log) every half second, 60 times more often than the app does.
            tasks.Add(Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        using var d = new DiagnosticsConnection(name);
                        using var t = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                        await d.ConnectAsync(t.Token);
                        await d.GetCurrentLogAsync(t.Token);
                        Interlocked.Increment(ref healthChecks);
                    }
                    catch (Exception) when (!stop.IsCancellationRequested) { Interlocked.Increment(ref healthFailures); }
                    catch (Exception) { }
                    await Task.Delay(500);
                }
            }));
            // The driver's sleep check, the way the driver runs it.
            tasks.Add(Task.Run(async () =>
            {
                var prev = DateTime.UtcNow; var awake = Stopwatch.StartNew(); var prevAwake = TimeSpan.Zero;
                while (!stop.IsCancellationRequested)
                {
                    var now = DateTime.UtcNow; var a = awake.Elapsed;
                    if (SleepDetector.IsSleep(now - prev, a - prevAwake, OperatingSystem.IsWindows())) Interlocked.Increment(ref sleepAlarms);
                    prev = now; prevAwake = a;
                    try { await Task.Delay(1000, stop.Token); } catch (OperationCanceledException) { }
                }
            }));

            // The test process plays the driver here, so its CPU and memory are what the watchdog would see.
            using var me = Process.GetCurrentProcess();
            var cpu0 = me.TotalProcessorTime; var t0 = DateTime.UtcNow;
            var end = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < end)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(5, seconds)));
                me.Refresh();
                var now = DateTime.UtcNow;
                var pct = (me.TotalProcessorTime - cpu0).TotalMilliseconds / (now - t0).TotalMilliseconds * 100;
                cpu0 = me.TotalProcessorTime; t0 = now;
                maxCpu = Math.Max(maxCpu, pct); maxRss = Math.Max(maxRss, me.WorkingSet64);
                Assert.Equal(1, await client.GetTabletsAsync().ContinueWith(t => t.IsCompletedSuccessfully ? 1 : 0));   // the app still gets answers
            }
            if (Environment.GetEnvironmentVariable("OTA_HEAVY_REPORT") is { Length: > 0 } report)
                File.AppendAllText(report, $"{DateTime.Now:HH:mm:ss} {(burnCpu ? "busy" : "calm")}: drops {drops}, closes {hostCloses} [{string.Join(" | ", closeLines)}], health {healthChecks}/{healthFailures} failed, pen {penReceived}, sleep {sleepAlarms}, cpu {maxCpu:0}%, mem {maxRss >> 20} MB\n");
            say($"{(burnCpu ? "busy Mac" : "calm Mac")} {seconds} s: app cut off {drops}, closed by the limits {hostCloses}, health checks {healthChecks} ok / {healthFailures} failed, pen reports at the app {penReceived}, sleep alarms {sleepAlarms}, CPU up to {maxCpu:0}%, memory up to {maxRss >> 20} MB");
            return new Result(drops, hostCloses, healthFailures, healthChecks, penReceived, sleepAlarms, maxCpu, maxRss >> 20);
        }
        finally
        {
            client.AutoReconnect = false;
            stop.Cancel();
            try { await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(5)); } catch { }
            client.Dispose();
        }
    }

    [Fact]
    public async Task Heavy_use_on_a_calm_Mac_raises_no_false_alarm()
    {
        var r = await RunPhaseAsync(burnCpu: false, Seconds, s => TestContext.Current.SendDiagnosticMessage(s));
        Console.WriteLine(r);
        Assert.Equal(0, r.AppDrops);
        Assert.Equal(0, r.HostCloses);
        Assert.Equal(0, r.HealthFailures);
        Assert.True(r.HealthChecks >= Seconds, $"only {r.HealthChecks} health checks");
        Assert.True(r.PenReportsReceived > Seconds * 100, $"only {r.PenReportsReceived} pen reports reached the app");
        Assert.Equal(0, r.SleepAlarms);
        // The watchdog's rule (150% CPU or 1 GB for a minute) would not have fired on this load.
        Assert.True(r.MaxCpuPercent < 150, $"the driver side used {r.MaxCpuPercent:0}% CPU");
        Assert.True(r.MaxResidentMB < 1024, $"{r.MaxResidentMB} MB");
    }

    [Fact]
    public async Task Heavy_use_on_a_busy_Mac_raises_no_false_alarm()
    {
        var r = await RunPhaseAsync(burnCpu: true, Seconds, s => TestContext.Current.SendDiagnosticMessage(s));
        Console.WriteLine(r);
        Assert.Equal(0, r.AppDrops);
        Assert.Equal(0, r.HostCloses);
        Assert.Equal(0, r.HealthFailures);
        Assert.Equal(0, r.SleepAlarms);
        Assert.True(r.PenReportsReceived > Seconds * 50, $"only {r.PenReportsReceived} pen reports reached the app");
    }

    [Fact]
    public async Task The_real_faults_are_still_caught()
    {
        var name = $"ota-heavy-{Guid.NewGuid():N}";
        var driver = new FakeDriver();
        var host = new RpcHost<FakeDriver>(name, ["DeviceReport"]);
        using var stop = new CancellationTokenSource();
        _ = Task.Run(() => host.Run(driver, stop.Token));
        try
        {
            using var stuck = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await stuck.ConnectAsync(5000);
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 100 && host.Clients == 0; i++) await Task.Delay(20);
            while (host.Clients > 0 && sw.Elapsed < TimeSpan.FromSeconds(30))
            {
                driver.Raise(new LogMessage { Group = "Flood", Message = new string('x', 2000) });
                await Task.Delay(2);
            }
            Assert.Equal(0, host.Clients);                         // a client that never reads is closed
            Assert.InRange(sw.Elapsed.TotalSeconds, 5, 25);         // after the 10 s limit, not before it
            Assert.True(SleepDetector.IsSleep(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(1), false));   // a real sleep still counts
        }
        finally { stop.Cancel(); }
    }
}
