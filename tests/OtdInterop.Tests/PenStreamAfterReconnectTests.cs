using System.Collections.Concurrent;
using System.IO.Pipes;
using StreamJsonRpc;
using Xunit;

namespace OtdInterop.Tests;

/// <summary>User report 24 Dec 2026 (Grok Bot's hard-limits review): after the driver closed the app's
/// connection, the app reconnected but the pen stream stayed off. A fake driver on a private pipe.</summary>
public class PenStreamAfterReconnectTests
{
    public sealed class FakeDriver
    {
        public ConcurrentQueue<bool> DebugCalls { get; } = new();
        public void SetTabletDebug(bool enabled) => DebugCalls.Enqueue(enabled);
    }

    private static async Task<(NamedPipeServerStream Pipe, JsonRpc Rpc)> AcceptAsync(string name, FakeDriver driver, CancellationToken ct)
    {
        var server = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await server.WaitForConnectionAsync(ct);
        var rpc = JsonRpc.Attach(server, driver);
        return (server, rpc);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (int i = 0; i < 200 && !condition(); i++) await Task.Delay(25);
        Assert.True(condition());
    }

    [Fact]
    public async Task The_pen_stream_comes_back_on_after_a_reconnect()
    {
        var name = $"ota-test-{Guid.NewGuid():N}";
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var client = new DaemonClient(NullOtdLog.Instance, name);
        try
        {
            var first = new FakeDriver();
            var accept1 = AcceptAsync(name, first, cancel.Token);
            _ = client.ConnectAsync(cancel.Token);
            var (pipe1, rpc1) = await accept1;
            await WaitFor(() => ((IDaemonSettingsChannel)client).Incarnation != 0);
            await client.SetTabletDebugAsync(true);
            await WaitFor(() => first.DebugCalls.Count == 1);

            var second = new FakeDriver();
            var accept2 = AcceptAsync(name, second, cancel.Token);
            rpc1.Dispose(); pipe1.Dispose();               // the driver closes the connection
            var (pipe2, rpc2) = await accept2;              // the app reconnects by itself
            await WaitFor(() => second.DebugCalls.Contains(true));
            Assert.Equal(1, client.PenStreamHolders);

            await client.SetTabletDebugAsync(false);        // the last holder lets go: stream off
            await WaitFor(() => second.DebugCalls.Contains(false));
            Assert.Equal(0, client.PenStreamHolders);
            rpc2.Dispose(); pipe2.Dispose();
        }
        finally { client.AutoReconnect = false; cancel.Cancel(); client.Dispose(); }
    }

    [Fact]
    public async Task Letting_go_while_disconnected_is_not_lost()
    {
        var name = $"ota-test-{Guid.NewGuid():N}";
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var client = new DaemonClient(NullOtdLog.Instance, name);
        try
        {
            var first = new FakeDriver();
            var accept1 = AcceptAsync(name, first, cancel.Token);
            _ = client.ConnectAsync(cancel.Token);
            var (pipe1, rpc1) = await accept1;
            await WaitFor(() => ((IDaemonSettingsChannel)client).Incarnation != 0);
            await client.SetTabletDebugAsync(true);
            await WaitFor(() => first.DebugCalls.Count == 1);

            rpc1.Dispose(); pipe1.Dispose();
            await WaitFor(() => ((IDaemonSettingsChannel)client).Incarnation == 0);
            await client.SetTabletDebugAsync(false);        // released while there is no driver
            Assert.Equal(0, client.PenStreamHolders);

            var second = new FakeDriver();
            var (pipe2, rpc2) = await AcceptAsync(name, second, cancel.Token);
            await WaitFor(() => ((IDaemonSettingsChannel)client).Incarnation != 0);
            await Task.Delay(300);
            Assert.DoesNotContain(true, second.DebugCalls);  // nobody wants it: not turned on
            rpc2.Dispose(); pipe2.Dispose();
        }
        finally { client.AutoReconnect = false; cancel.Cancel(); client.Dispose(); }
    }
}
