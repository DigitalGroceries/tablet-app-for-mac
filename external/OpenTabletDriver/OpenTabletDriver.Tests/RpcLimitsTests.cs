using System;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using OpenTabletDriver.Desktop.RPC;
using OpenTabletDriver.Plugin.Logging;
using StreamJsonRpc;
using Xunit;
using Xunit.Abstractions;

namespace OpenTabletDriver.Tests
{
    /// <summary>Hard limits on the driver's connections (user report 24 Dec 2026, decided with Grok Bot).
    /// Private pipes only, never the real driver's.</summary>
    [Collection(nameof(ClosedClientLogLoopTests))]
    public class RpcLimitsTests(ITestOutputHelper output)
    {
        private static string Pipe() => "OTD-Test-Limits-" + Guid.NewGuid().ToString("N")[..8];

        [Fact]
        public async Task A_client_that_stops_reading_is_closed_even_with_pen_reports_off()
        {
            var pipe = Pipe();
            var host = new ClosedClientLogLoopTests.FakeDaemon();
            var rpcHost = new RpcHost<ClosedClientLogLoopTests.FakeDaemon>(pipe, ["DeviceReport"], new RpcLimits(TimeSpan.FromSeconds(1), 200, 16));
            using var cts = new CancellationTokenSource();
            try
            {
                _ = Task.Run(() => rpcHost.Run(host, cts.Token));
                using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                await client.ConnectAsync(5000);
                for (int i = 0; i < 50 && host.Subscribers == 0; i++) await Task.Delay(20);
                Assert.True(host.Subscribers > 0);
                // Only log lines (no pen reports), and the client never reads.
                var payload = new string('x', 2000);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (host.Subscribers > 0 && sw.Elapsed < TimeSpan.FromSeconds(20))
                {
                    host.Raise(this, new LogMessage { Group = "T", Message = payload });
                    await Task.Delay(2);
                }
                output.WriteLine($"stuck client closed after {sw.Elapsed.TotalSeconds:0.0} s; clients now {rpcHost.Clients}");
                Assert.Equal(0, host.Subscribers);
                Assert.True(sw.Elapsed < TimeSpan.FromSeconds(15));
            }
            finally { cts.Cancel(); }
        }

        [Fact]
        public async Task No_more_clients_than_the_limit()
        {
            var pipe = Pipe();
            var host = new ClosedClientLogLoopTests.FakeDaemon();
            var rpcHost = new RpcHost<ClosedClientLogLoopTests.FakeDaemon>(pipe, null, new RpcLimits(TimeSpan.FromSeconds(10), 200, 2));
            using var cts = new CancellationTokenSource();
            try
            {
                _ = Task.Run(() => rpcHost.Run(host, cts.Token));
                var rpcs = new JsonRpc[3];
                var pipes = new NamedPipeClientStream[3];
                for (int i = 0; i < 3; i++)
                {
                    pipes[i] = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                    await pipes[i].ConnectAsync(5000);
                    rpcs[i] = JsonRpc.Attach(pipes[i]);
                    await Task.Delay(200);
                }
                Assert.Equal(1, await rpcs[0].InvokeAsync<int>("Ping"));
                Assert.Equal(1, await rpcs[1].InvokeAsync<int>("Ping"));
                await Assert.ThrowsAnyAsync<Exception>(() => rpcs[2].InvokeAsync<int>("Ping").WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.Equal(2, rpcHost.Clients);
                foreach (var r in rpcs) r.Dispose();
                foreach (var p in pipes) p.Dispose();
            }
            finally { cts.Cancel(); }
        }

        [Fact]
        public async Task A_client_that_keeps_reading_is_never_closed()
        {
            var pipe = Pipe();
            var host = new ClosedClientLogLoopTests.FakeDaemon();
            var rpcHost = new RpcHost<ClosedClientLogLoopTests.FakeDaemon>(pipe, ["DeviceReport"], new RpcLimits(TimeSpan.FromSeconds(1), 200, 16));
            using var cts = new CancellationTokenSource();
            try
            {
                _ = Task.Run(() => rpcHost.Run(host, cts.Token));
                using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                await client.ConnectAsync(5000);
                using var rpc = new JsonRpc(client);
                int got = 0;
                rpc.AddLocalRpcMethod("Message", new Action<LogMessage>(_ => Interlocked.Increment(ref got)));
                rpc.StartListening();
                await rpc.InvokeAsync<int>("Ping");
                var payload = new string('x', 2000);
                for (int i = 0; i < 1500; i++) { host.Raise(this, new LogMessage { Group = "T", Message = payload }); await Task.Delay(2); }
                Assert.Equal(1, await rpc.InvokeAsync<int>("Ping"));
                output.WriteLine($"reading client got {got} of 1500 lines");
                Assert.True(host.Subscribers > 0);
            }
            finally { cts.Cancel(); }
        }
    }
}
