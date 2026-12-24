using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OpenTabletDriver.Desktop.RPC;
using OpenTabletDriver.Plugin.Logging;
using SysDirectory = System.IO.Directory;

namespace OpenTabletDriver.Daemon
{
    public sealed class LogFile : IDisposable
    {
        private const int MAX_LOG_FILES = 20;
        private readonly JsonLogWriter _writer;
        private bool _disposed;

        public string Directory { get; }

        public LogFile(string logDirectory)
        {
            Directory = logDirectory;
            PrepareDirectory(logDirectory);
            // A new file at 20 MB and at most 10,000 waiting lines (user report 24 Dec 2026).
            bool first = true;
            _writer = new JsonLogWriter(() =>
            {
                if (!first) PrepareDirectory(Directory);   // the 20-file limit holds within one run too
                first = false;
                int? i = null;
                var currentDate = DateTime.Now;
                string? logFile;
                while (File.Exists(logFile = GetFileName(Directory, currentDate, i)))
                    i = (i + 1) ?? 1;
                return logFile;
            });
        }

        private string _fileName => _writer.CurrentFile;

        public void Write(LogMessage message) => _writer.Write(message);

        public IEnumerable<LogMessage> Read()
        {
            using var file = File.Open(_fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(file);
            using var jsonReader = new JsonTextReader(reader);

            while (jsonReader.Read())
            {
                if (jsonReader.TokenType == JsonToken.StartObject)
                {
                    LogMessage? logMessage = null;
                    try
                    {
                        logMessage = JsonConvert.DeserializeObject<LogMessage>(JObject.Load(jsonReader).ToString());
                    }
                    catch
                    {
                        // ignored
                    }

                    if (logMessage != null)
                        yield return logMessage;
                }
            }
        }

        private static string GetFileName(string directory, DateTime date, int? index = null)
        {
            var fileName = date.ToUniversalTime().ToString("u").Replace(":", "_");
            if (index.HasValue)
                fileName += $"-{index.Value}";
            fileName += ".log.json";
            return Path.Combine(directory, fileName);
        }

        private static void PrepareDirectory(string directory)
        {
            if (!SysDirectory.Exists(directory))
                SysDirectory.CreateDirectory(directory);

            var files = SysDirectory.GetFiles(directory, "*.log.json");
            if (files.Length < MAX_LOG_FILES)
                return;

            Array.Sort(files);

            for (var i = 0; i <= files.Length - MAX_LOG_FILES; i++)
            {
                try
                {
                    File.Delete(files[i]);
                }
                catch
                {
                    // ignored
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _writer.Dispose();
            _disposed = true;
        }
    }
}
