using System;
using System.Collections.Generic;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Logging;
using StreamJsonRpc;

namespace OpenTabletDriver.Desktop.RPC
{
    /// <param name="pipeName">The pipe clients connect to.</param>
    /// <param name="lossyEvents">Events (by name) that may be skipped for a client that has not yet
    /// taken the previous one, e.g. the pen-report stream. Other events always go to every client.</param>
    /// <summary>Hard limits per driver (user report 24 Dec 2026, decided with Grok Bot).</summary>
    /// <param name="StuckAfter">A client whose oldest unfinished send is this old has stopped reading: it is closed.</param>
    /// <param name="MaxPending">At most this many unfinished sends per client; newer events for it are dropped.</param>
    /// <param name="MaxClients">At most this many clients at once; a newer one is closed straight away.</param>
    public sealed record RpcLimits(TimeSpan StuckAfter, int MaxPending, int MaxClients)
    {
        public static RpcLimits Default { get; } = new(TimeSpan.FromSeconds(10), 200, 16);
    }

    public class RpcHost<T>(string pipeName, IEnumerable<string>? lossyEvents = null, RpcLimits? limits = null)
        where T : class
    {
        private readonly HashSet<string> _lossy = new(lossyEvents ?? Array.Empty<string>(), StringComparer.Ordinal);
        private readonly RpcLimits _limits = limits ?? RpcLimits.Default;
        private int _clients;

        /// <summary>Clients connected right now (for tests).</summary>
        public int Clients => Volatile.Read(ref _clients);

        public event EventHandler<bool>? ConnectionStateChanged;
        /// <summary>Raised when a limit closes a client (with the reason), besides the log line.</summary>
        public event Action<string>? LimitHit;

        public async Task Run(T host, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                var stream = CreateStream();
                try
                {
                    await stream.WaitForConnectionAsync(ct);
                }
                catch (OperationCanceledException) { } // ignore exceptions caused by daemon shutting down

                _ = RespondToRpcRequestAsync(host, stream, ct);
            }
        }

        private async Task RespondToRpcRequestAsync(T host, NamedPipeServerStream stream, CancellationToken ct)
        {
            if (!stream.IsConnected) { await stream.DisposeAsync(); return; }
            if (Interlocked.Increment(ref _clients) > _limits.MaxClients)
            {
                Interlocked.Decrement(ref _clients);
                var why = $"More than {_limits.MaxClients} clients at once: the newest one was closed.";
                Log.Write("IPC", why, LogLevel.Warning);
                LimitHit?.Invoke(why);
                await stream.DisposeAsync();
                return;
            }
            List<Action> unsubscribe = new();
            using var watchStop = new CancellationTokenSource();
            try
            {
                using var rpc = new JsonRpc(stream, stream);
                var client = new ClientSends(_limits);
                // Same target as before, but this host forwards the events itself (user report 24 Dec 2026):
                // StreamJsonRpc's own forwarding sends every event to every client and forgets the send,
                // so for a client that stopped reading, every pen report queued up, and each one later
                // failed unobserved (17,627 "connection closed" lines in 26 minutes, driver at 573% CPU).
                rpc.AddLocalRpcTarget(host, new JsonRpcTargetOptions { NotifyClientOfEvents = false });
                rpc.ExceptionStrategy = ExceptionProcessing.ISerializable;
                foreach (var ev in typeof(T).GetEvents(BindingFlags.Public | BindingFlags.Instance))
                    if (Forward(rpc, host, ev, client) is { } undo)
                        unsubscribe.Add(undo);
                ConnectionStateChanged?.Invoke(this, true);
                rpc.StartListening();
                _ = WatchForStuckAsync(rpc, client, watchStop.Token);
                await rpc.Completion.WaitAsync(ct);
            }
            catch (TaskCanceledException) { } // ignore exceptions caused by daemon shutting down
            catch (Exception ex)
            {
                Log.Exception(ex);
            }
            finally
            {
                watchStop.Cancel();
                foreach (var undo in unsubscribe) undo();
                Interlocked.Decrement(ref _clients);
            }

            ConnectionStateChanged?.Invoke(this, false);
            await stream.DisposeAsync();
        }

        /// <summary>Closes the client once a send to it has waited longer than the limit: it has stopped reading.</summary>
        private async Task WatchForStuckAsync(JsonRpc rpc, ClientSends client, CancellationToken stop)
        {
            var tick = TimeSpan.FromMilliseconds(Math.Clamp(_limits.StuckAfter.TotalMilliseconds / 10, 50, 1000));
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    await Task.Delay(tick, stop);
                    if (client.StuckFor() is { } age && age > _limits.StuckAfter)
                    {
                        var why = $"A client stopped reading ({client.Pending} messages waiting for {age.TotalSeconds:0} s): it was closed.";
                        Log.Write("IPC", why, LogLevel.Warning);
                        LimitHit?.Invoke(why);
                        rpc.Dispose();
                        return;
                    }
                }
            }
            catch (OperationCanceledException) { }
        }

        /// <summary>Unfinished sends to one client. Sends to a pipe finish in order, so any finished send
        /// means the client is reading; the clock restarts then.</summary>
        private sealed class ClientSends(RpcLimits limits)
        {
            private readonly object _lock = new();
            private int _pending;
            private long _since;

            public int Pending { get { lock (_lock) return _pending; } }

            public bool TryStart()
            {
                lock (_lock)
                {
                    if (_pending >= limits.MaxPending) return false;
                    if (_pending++ == 0) _since = System.Diagnostics.Stopwatch.GetTimestamp();
                    return true;
                }
            }

            public void Finished()
            {
                lock (_lock)
                {
                    if (_pending > 0) _pending--;
                    _since = System.Diagnostics.Stopwatch.GetTimestamp();
                }
            }

            public TimeSpan? StuckFor()
            {
                lock (_lock)
                    return _pending == 0 ? null : System.Diagnostics.Stopwatch.GetElapsedTime(_since);
            }
        }

        private Action? Forward(JsonRpc rpc, T host, EventInfo ev, ClientSends client)
        {
            var type = ev.EventHandlerType;
            if (type == null) return null;
            Delegate handler;
            if (type == typeof(EventHandler))
                handler = new EventHandler(new EventSender(rpc, ev.Name, null, _lossy.Contains(ev.Name), client).OnPlain);
            else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(EventHandler<>))
            {
                var argType = type.GetGenericArguments()[0];
                var sender = new EventSender(rpc, ev.Name, argType, _lossy.Contains(ev.Name), client);
                handler = Delegate.CreateDelegate(type, sender,
                    typeof(EventSender).GetMethod(nameof(EventSender.OnTyped))!.MakeGenericMethod(argType));
            }
            else return null;
            ev.AddEventHandler(host, handler);
            return () => ev.RemoveEventHandler(host, handler);
        }

        /// <summary>Sends one event to one client, the way StreamJsonRpc did (one argument, the event
        /// data), but watches the send: a lossy event is skipped while the previous one is still on its
        /// way, and a send that fails because the client has gone is dropped quietly.</summary>
        private sealed class EventSender(JsonRpc rpc, string name, Type? argType, bool lossy, ClientSends client)
        {
            private int _pending;

            public void OnPlain(object? sender, EventArgs args) => Send(args);
            public void OnTyped<TArgs>(object? sender, TArgs args) => Send(args);

            private void Send(object? args)
            {
                if (lossy && Interlocked.CompareExchange(ref _pending, 1, 0) != 0) return;
                if (!client.TryStart()) { if (lossy) Volatile.Write(ref _pending, 0); return; }   // too many waiting: dropped
                Task send;
                try
                {
                    send = argType == null ? rpc.NotifyAsync(name, [args]) : rpc.NotifyAsync(name, [args], [argType]);
                }
                catch (Exception) { client.Finished(); Volatile.Write(ref _pending, 0); return; }   // already closed
                send.ContinueWith(t =>
                {
                    _ = t.Exception;   // observed: a closed client is not a driver problem
                    client.Finished();
                    Volatile.Write(ref _pending, 0);
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }

        private NamedPipeServerStream CreateStream()
        {
            return new NamedPipeServerStream(
                pipeName,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.WriteThrough | PipeOptions.CurrentUserOnly
            );
        }
    }
}
