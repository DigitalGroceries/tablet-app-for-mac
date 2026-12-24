using System;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Newtonsoft.Json;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Logging;

namespace OpenTabletDriver.Desktop.RPC
{
    /// <summary>
    /// Writes the driver's log as JSON arrays, with two hard limits (user report 24 Dec 2026, decided with
    /// Grok Bot): a file that reaches <c>maxBytes</c> is closed and a new one started, and at most
    /// <c>maxQueue</c> lines wait to be written (the oldest are dropped, and a note says how many).
    /// Before, one long-running driver wrote one file of any size, and its queue had no limit.
    /// </summary>
    public sealed class JsonLogWriter : IDisposable
    {
        public const long DefaultMaxBytes = 20L * 1024 * 1024;
        public const int DefaultMaxQueue = 10_000;

        private readonly Func<string> _nextFile;
        private readonly long _maxBytes;
        private readonly Channel<LogMessage> _channel;
        private readonly CancellationTokenSource _cts = new();
        private Task? _loop;
        private int _dropped;
        private volatile string _currentFile = "";

        /// <param name="nextFile">Returns the path of a new, unused log file.</param>
        public JsonLogWriter(Func<string> nextFile, long maxBytes = DefaultMaxBytes, int maxQueue = DefaultMaxQueue, bool start = true)
        {
            _nextFile = nextFile;
            _maxBytes = maxBytes;
            _channel = Channel.CreateBounded(new BoundedChannelOptions(maxQueue) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
                (LogMessage _) => Interlocked.Increment(ref _dropped));
            if (start) Start();
        }

        /// <summary>The file being written now.</summary>
        public string CurrentFile => _currentFile;

        public void Start() => _loop ??= Task.Factory.StartNew(Loop, _cts.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();

        public void Write(LogMessage message) => _channel.Writer.TryWrite(message);

        /// <summary>Writes what is queued and closes the file (tests, shutdown).</summary>
        public async Task CompleteAsync()
        {
            _channel.Writer.TryComplete();
            if (_loop != null) await _loop.ConfigureAwait(false);
        }

        private async Task Loop()
        {
            var token = _cts.Token;
            FileStream? stream = null;
            StreamWriter? writer = null;
            long written = 0;
            try
            {
                async Task Open()
                {
                    _currentFile = _nextFile();
                    stream = File.Open(_currentFile, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite);
                    writer = new StreamWriter(stream);
                    await writer.WriteLineAsync("[");
                    written = 2;
                }
                async Task Close()
                {
                    if (writer == null) return;
                    await writer.WriteLineAsync("]");
                    await writer.FlushAsync();
                    await writer.DisposeAsync();
                    writer = null; stream = null;
                }
                async Task Put(LogMessage m)
                {
                    var line = JsonConvert.SerializeObject(m, Formatting.Indented) + ",";
                    await writer!.WriteLineAsync(line);
                    written += line.Length + 1;
                }

                await Open();
                await foreach (var message in _channel.Reader.ReadAllAsync(token))
                {
                    if (Interlocked.Exchange(ref _dropped, 0) is var dropped and > 0)
                        await Put(new LogMessage { Group = "Log", Message = $"{dropped} log lines were dropped: too many were waiting to be written.", Level = LogLevel.Warning });
                    await Put(message);
                    if (_channel.Reader.Count == 0) await writer!.FlushAsync();
                    if (written >= _maxBytes) { await Close(); await Open(); }
                }
                await Close();
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (writer != null) { try { await writer.FlushAsync(); await writer.DisposeAsync(); } catch { } }
            }
        }

        public void Dispose()
        {
            _channel.Writer.TryComplete();
            try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { }
            _cts.Cancel();
            _cts.Dispose();
        }
    }
}
