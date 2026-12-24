using System;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenTabletDriver.Desktop.RPC;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Logging;
using StreamJsonRpc;
using Xunit;
using Xunit.Abstractions;

namespace OpenTabletDriver.Tests
{
    /// <summary>
    /// User report 24 Dec 2026 (PTH-851, macOS 27): after sleep the driver ran at 573% CPU and its log
    /// had 17,627 "A client connection closed" lines in 26 minutes. This reproduces the daemon's own
    /// wiring on a private pipe (never the real driver's): every log line is sent to every client
    /// (DriverDaemon: Log.Output -> Message event), and a failed send to a closed client is logged
    /// again (Program: UnobservedTaskException -> Log.Debug). The test checks that, once the clients
    /// are gone and nothing new happens, the "connection closed" lines stop by themselves.
    /// </summary>
    [CollectionDefinition(nameof(ClosedClientLogLoopTests), DisableParallelization = true)]
    [Collection(nameof(ClosedClientLogLoopTests))]
    public class ClosedClientLogLoopTests(ITestOutputHelper output)
    {
        public class FakeDaemon
        {
            public event EventHandler<LogMessage>? Message;
            public event EventHandler<LogMessage>? DeviceReport;
            public void Raise(object? sender, LogMessage m) => Message?.Invoke(sender, m);
            public void Report(object? sender, LogMessage m) => DeviceReport?.Invoke(sender, m);
            public int Subscribers => Message?.GetInvocationList().Length ?? 0;
            public Task<int> Ping() => Task.FromResult(1);
        }

        // Same test as OpenTabletDriver.Daemon.Program.IsClosedRpcConnection.
        private static bool IsClosedRpcConnection(AggregateException ex)
        {
            var inner = ex.Flatten().InnerExceptions;
            return inner.Count > 0 && inner.All(i =>
                i is ObjectDisposedException { ObjectName: "StreamJsonRpc.JsonRpc" }
                || i.GetType().FullName == "StreamJsonRpc.ConnectionLostException");
        }

        [Fact]
        public async Task Closed_connection_lines_stop_once_clients_are_gone()
        {
            var pipe = "OTD-Test-LogLoop-" + Guid.NewGuid().ToString("N")[..8];
            var host = new FakeDaemon();
            int closedLines = 0;
            EventHandler<LogMessage> toClients = (s, m) =>
            {
                if (m.Message?.StartsWith("A client connection closed") == true) Interlocked.Increment(ref closedLines);
                host.Raise(s, m);
            };
            EventHandler<UnobservedTaskExceptionEventArgs> unobserved = (_, e) =>
            {
                if (IsClosedRpcConnection(e.Exception))
                    Log.Debug("JsonRpc", "A client connection closed: " + e.Exception.InnerException?.Message);
                e.SetObserved();
            };
            Log.Output += toClients;
            TaskScheduler.UnobservedTaskException += unobserved;
            using var cts = new CancellationTokenSource();
            try
            {
                _ = Task.Run(() => new RpcHost<FakeDaemon>(pipe).Run(host, cts.Token));

                // Like the app: a client connects, asks something, and closes, while the driver keeps
                // writing log lines. Several rounds, the way the app's health check reconnects.
                for (int round = 0; round < 20; round++)
                {
                    var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                    await client.ConnectAsync(5000);
                    var rpc = JsonRpc.Attach(client);
                    await rpc.InvokeAsync<int>("Ping");
                    var writer = Task.Run(() => { for (int i = 0; i < 50; i++) Log.Write("Test", "line " + i); });
                    rpc.Dispose(); client.Dispose();
                    await writer;
                }

                // Nothing new happens from here on. Let the finalizer report the failed sends.
                int Sample() { for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); } return Volatile.Read(ref closedLines); }
                await Task.Delay(1000);
                int settled = Sample();
                for (int i = 0; i < 20; i++) { await Task.Delay(100); Sample(); }
                int later = Sample();
                output.WriteLine($"closed-connection lines: after 1 s {settled}, 2 s later {later}; subscribers now {host.Subscribers}");

                Assert.Equal(0, host.Subscribers);
                Assert.Equal(settled, later);
            }
            finally
            {
                cts.Cancel();
                Log.Output -= toClients;
                TaskScheduler.UnobservedTaskException -= unobserved;
            }
        }
            [Fact]
        public async Task Short_clients_during_a_pen_report_stream()
        {
            var pipe = "OTD-Test-LogLoop-" + Guid.NewGuid().ToString("N")[..8];
            var host = new FakeDaemon();
            int closedLines = 0;
            EventHandler<LogMessage> toClients = (s, m) =>
            {
                if (m.Message?.StartsWith("A client connection closed") == true) Interlocked.Increment(ref closedLines);
                host.Raise(s, m);
            };
            EventHandler<UnobservedTaskExceptionEventArgs> unobserved = (_, e) =>
            {
                if (IsClosedRpcConnection(e.Exception))
                    Log.Debug("JsonRpc", "A client connection closed: " + e.Exception.InnerException?.Message);
                e.SetObserved();
            };
            Log.Output += toClients;
            TaskScheduler.UnobservedTaskException += unobserved;
            using var cts = new CancellationTokenSource();
            try
            {
                _ = Task.Run(() => new RpcHost<FakeDaemon>(pipe).Run(host, cts.Token));
                // Pen reports while tablet debugging is on: one event to every client every ~5 ms.
                var stream = Task.Run(async () =>
                {
                    var payload = new string('x', 300);
                    while (!cts.IsCancellationRequested) { host.Raise(this, new LogMessage { Group = "Report", Message = payload }); await Task.Delay(5); }
                });
                const int rounds = 10;
                for (int round = 0; round < rounds; round++)
                {
                    var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                    await client.ConnectAsync(5000);
                    var rpc = JsonRpc.Attach(client);
                    await rpc.InvokeAsync<int>("Ping");
                    await Task.Delay(1000);
                    rpc.Dispose(); client.Dispose();
                    await Task.Delay(200);
                }
                for (int i = 0; i < 10; i++) { await Task.Delay(100); GC.Collect(); GC.WaitForPendingFinalizers(); }
                output.WriteLine($"{rounds} short clients during a report stream: {Volatile.Read(ref closedLines)} closed-connection lines, subscribers {host.Subscribers}");
                Assert.True(Volatile.Read(ref closedLines) <= rounds * 2, $"{closedLines} lines for {rounds} closed clients");
            }
            finally
            {
                cts.Cancel();
                Log.Output -= toClients;
                TaskScheduler.UnobservedTaskException -= unobserved;
            }
        }
            [Fact]
        public async Task A_client_that_stops_reading_during_a_pen_report_stream()
        {
            var pipe = "OTD-Test-LogLoop-" + Guid.NewGuid().ToString("N")[..8];
            var host = new FakeDaemon();
            int closedLines = 0;
            EventHandler<LogMessage> toClients = (s, m) =>
            {
                if (m.Message?.StartsWith("A client connection closed") == true) Interlocked.Increment(ref closedLines);
                host.Raise(s, m);
            };
            EventHandler<UnobservedTaskExceptionEventArgs> unobserved = (_, e) =>
            {
                if (IsClosedRpcConnection(e.Exception))
                    Log.Debug("JsonRpc", "A client connection closed: " + e.Exception.InnerException?.Message);
                e.SetObserved();
            };
            Log.Output += toClients;
            TaskScheduler.UnobservedTaskException += unobserved;
            using var cts = new CancellationTokenSource();
            try
            {
                _ = Task.Run(() => new RpcHost<FakeDaemon>(pipe, ["DeviceReport"]).Run(host, cts.Token));
                var me = System.Diagnostics.Process.GetCurrentProcess();
                var cpu0 = me.TotalProcessorTime;
                var stream = Task.Run(async () =>
                {
                    var payload = new string('x', 300);
                    while (!cts.IsCancellationRequested) { host.Report(this, new LogMessage { Group = "Report", Message = payload }); await Task.Delay(5); }
                });
                await Task.Delay(1000); me.Refresh(); var cpuIdle = me.TotalProcessorTime - cpu0;
                // A client that connects and then never reads (an app stuck after wake), for 5 s, then closes.
                var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                await client.ConnectAsync(5000);
                await Task.Delay(300);
                me.Refresh(); var cpu1 = me.TotalProcessorTime;
                long mem0 = GC.GetTotalMemory(true);
                int stall = int.TryParse(Environment.GetEnvironmentVariable("OTD_TEST_STALL_SECONDS"), out var st) ? st : 5;
                int thr0 = System.Threading.ThreadPool.ThreadCount;
                for (int sec = 0; sec < stall; sec++)
                {
                    await Task.Delay(1000);
                    if (sec % 10 == 9) { me.Refresh(); output.WriteLine($"  stuck {sec + 1} s: CPU so far {(me.TotalProcessorTime - cpu1).TotalMilliseconds / (sec + 1):0} ms/s, managed memory {GC.GetTotalMemory(false) / 1048576} MB (was {mem0 / 1048576}), pool threads {System.Threading.ThreadPool.ThreadCount} (was {thr0})"); }
                }
                me.Refresh(); var cpuStuck = (me.TotalProcessorTime - cpu1) / stall * 5;
                int subsStuck = host.Subscribers;
                client.Dispose();
                for (int i = 0; i < 20; i++) { await Task.Delay(100); GC.Collect(); GC.WaitForPendingFinalizers(); }
                output.WriteLine($"stuck client: CPU {cpuIdle.TotalMilliseconds:0} ms per 1 s with no client, {cpuStuck.TotalMilliseconds / 5:0} ms per 1 s while stuck; subscribers while stuck {subsStuck}; closed-connection lines after it closed {Volatile.Read(ref closedLines)}; subscribers now {host.Subscribers}");
                Assert.True(Volatile.Read(ref closedLines) <= 2, $"{closedLines} lines for 1 closed client");
                Assert.True(GC.GetTotalMemory(true) - mem0 < 20 * 1048576, "pen reports queued up for the stuck client");
            }
            finally
            {
                cts.Cancel();
                Log.Output -= toClients;
                TaskScheduler.UnobservedTaskException -= unobserved;
            }
        }
            [Fact]
        public async Task A_client_still_gets_every_driver_message_and_pen_reports()
        {
            var pipe = "OTD-Test-LogLoop-" + Guid.NewGuid().ToString("N")[..8];
            var host = new FakeDaemon();
            using var cts = new CancellationTokenSource();
            try
            {
                _ = Task.Run(() => new RpcHost<FakeDaemon>(pipe, ["DeviceReport"]).Run(host, cts.Token));
                var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                await client.ConnectAsync(5000);
                var rpc = new JsonRpc(client);
                var messages = new System.Collections.Concurrent.ConcurrentQueue<string>();
                int reports = 0;
                rpc.AddLocalRpcMethod("Message", new Action<LogMessage>(m => messages.Enqueue(m.Message!)));
                rpc.AddLocalRpcMethod("DeviceReport", new Action<LogMessage>(_ => Interlocked.Increment(ref reports)));
                rpc.StartListening();
                await rpc.InvokeAsync<int>("Ping");
                for (int i = 0; i < 20; i++) host.Raise(this, new LogMessage { Group = "T", Message = "m" + i });
                for (int i = 0; i < 20; i++) { host.Report(this, new LogMessage { Group = "R", Message = "r" }); await Task.Delay(20); }
                for (int i = 0; i < 50 && (messages.Count < 20 || reports < 15); i++) await Task.Delay(50);
                output.WriteLine($"messages {messages.Count}/20, pen reports {reports}/20");
                Assert.Equal(Enumerable.Range(0, 20).Select(i => "m" + i), messages);
                Assert.True(reports >= 15, $"only {reports} of 20 pen reports arrived at a client that keeps up");
                rpc.Dispose(); client.Dispose();
                for (int i = 0; i < 20 && host.Subscribers > 0; i++) await Task.Delay(50);
                Assert.Equal(0, host.Subscribers);
            }
            finally { cts.Cancel(); }
        }
    }
}
