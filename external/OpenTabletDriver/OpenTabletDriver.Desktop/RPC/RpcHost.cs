using System;
using System.Collections.Generic;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using OpenTabletDriver.Plugin;
using StreamJsonRpc;

namespace OpenTabletDriver.Desktop.RPC
{
    /// <param name="pipeName">The pipe clients connect to.</param>
    /// <param name="lossyEvents">Events (by name) that may be skipped for a client that has not yet
    /// taken the previous one, e.g. the pen-report stream. Other events always go to every client.</param>
    public class RpcHost<T>(string pipeName, IEnumerable<string>? lossyEvents = null)
        where T : class
    {
        private readonly HashSet<string> _lossy = new(lossyEvents ?? Array.Empty<string>(), StringComparer.Ordinal);

        public event EventHandler<bool>? ConnectionStateChanged;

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
            List<Action> unsubscribe = new();
            try
            {
                using var rpc = new JsonRpc(stream, stream);
                // Same target as before, but this host forwards the events itself (user report 24 Dec 2026):
                // StreamJsonRpc's own forwarding sends every event to every client and forgets the send,
                // so for a client that stopped reading, every pen report queued up, and each one later
                // failed unobserved (17,627 "connection closed" lines in 26 minutes, driver at 573% CPU).
                rpc.AddLocalRpcTarget(host, new JsonRpcTargetOptions { NotifyClientOfEvents = false });
                rpc.ExceptionStrategy = ExceptionProcessing.ISerializable;
                foreach (var ev in typeof(T).GetEvents(BindingFlags.Public | BindingFlags.Instance))
                    if (Forward(rpc, host, ev) is { } undo)
                        unsubscribe.Add(undo);
                ConnectionStateChanged?.Invoke(this, true);
                rpc.StartListening();
                await rpc.Completion.WaitAsync(ct);
            }
            catch (TaskCanceledException) { } // ignore exceptions caused by daemon shutting down
            catch (Exception ex)
            {
                Log.Exception(ex);
            }
            finally
            {
                foreach (var undo in unsubscribe) undo();
            }

            ConnectionStateChanged?.Invoke(this, false);
            await stream.DisposeAsync();
        }

        private Action? Forward(JsonRpc rpc, T host, EventInfo ev)
        {
            var type = ev.EventHandlerType;
            if (type == null) return null;
            Delegate handler;
            if (type == typeof(EventHandler))
                handler = new EventHandler(new EventSender(rpc, ev.Name, null, _lossy.Contains(ev.Name)).OnPlain);
            else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(EventHandler<>))
            {
                var argType = type.GetGenericArguments()[0];
                var sender = new EventSender(rpc, ev.Name, argType, _lossy.Contains(ev.Name));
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
        private sealed class EventSender(JsonRpc rpc, string name, Type? argType, bool lossy)
        {
            private int _pending;

            public void OnPlain(object? sender, EventArgs args) => Send(args);
            public void OnTyped<TArgs>(object? sender, TArgs args) => Send(args);

            private void Send(object? args)
            {
                if (lossy && Interlocked.CompareExchange(ref _pending, 1, 0) != 0) return;
                Task send;
                try
                {
                    send = argType == null ? rpc.NotifyAsync(name, [args]) : rpc.NotifyAsync(name, [args], [argType]);
                }
                catch (Exception) { Volatile.Write(ref _pending, 0); return; }   // already closed
                send.ContinueWith(t =>
                {
                    _ = t.Exception;   // observed: a closed client is not a driver problem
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
