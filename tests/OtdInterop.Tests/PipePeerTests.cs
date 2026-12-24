using System.IO.Pipes;
using Xunit;

namespace OtdInterop.Tests;

/// <summary>User report 24 Dec 2026: on a Mac the app could not name the driver it was connected to,
/// so quitting never stopped it. The connection itself names the process on the other end.</summary>
public class PipePeerTests
{
    [Fact]
    public async Task The_connection_names_the_process_on_the_other_end()
    {
        if (OperatingSystem.IsWindows()) return;   // Windows uses GetNamedPipeServerProcessId
        var name = "OTA-PeerTest-" + Guid.NewGuid().ToString("N")[..8];
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var accept = server.WaitForConnectionAsync(TestContext.Current.CancellationToken);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000, TestContext.Current.CancellationToken);
        await accept;

        Assert.Equal(Environment.ProcessId, PipePeer.ProcessId(client.SafePipeHandle));
        Assert.Equal(Environment.ProcessId, PipePeer.ProcessId(server.SafePipeHandle));
    }

    [Fact]
    public async Task A_closed_or_missing_connection_names_nobody()
    {
        Assert.Null(PipePeer.ProcessId(null));
        if (OperatingSystem.IsWindows()) return;
        var name = "OTA-PeerTest-" + Guid.NewGuid().ToString("N")[..8];
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var accept = server.WaitForConnectionAsync(TestContext.Current.CancellationToken);
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000, TestContext.Current.CancellationToken);
        await accept;
        var handle = client.SafePipeHandle;
        client.Dispose();
        Assert.Null(PipePeer.ProcessId(handle));
    }
}
