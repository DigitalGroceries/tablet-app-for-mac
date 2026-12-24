using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OpenTabletDriver.Plugin.Logging;
using Xunit;
using Xunit.Abstractions;

namespace OpenTabletDriver.Tests
{
    /// <summary>User report 24 Dec 2026: what one GetCurrentLog costs the driver on a big log file
    /// (the app's health check asks for it every 30 s). Runs only when OTD_TEST_LOG_FILE is set.</summary>
    public class LogReadCostTests(ITestOutputHelper output)
    {
        [Fact]
        public async Task Time_reading_a_big_log()
        {
            var path = Environment.GetEnvironmentVariable("OTD_TEST_LOG_FILE");
            if (string.IsNullOrEmpty(path)) return;
            var log = new Reader(path);
            var me = Process.GetCurrentProcess();
            var sw = Stopwatch.StartNew(); var cpu = me.TotalProcessorTime;
            int n = log.Read().Count();
            me.Refresh();
            output.WriteLine($"one read: {n} entries, {sw.ElapsedMilliseconds} ms, CPU {(me.TotalProcessorTime - cpu).TotalMilliseconds:0} ms");
            sw.Restart(); cpu = me.TotalProcessorTime;
            var counts = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => log.Read().Count())));
            me.Refresh();
            output.WriteLine($"4 reads at once: {sw.ElapsedMilliseconds} ms wall, CPU {(me.TotalProcessorTime - cpu).TotalMilliseconds:0} ms = {(me.TotalProcessorTime - cpu).TotalMilliseconds / sw.ElapsedMilliseconds * 100:0}% CPU");
            Assert.All(counts, c => Assert.Equal(n, c));
        }
    
        // Same code as OpenTabletDriver.Daemon.LogFile.Read (GetCurrentLog).
        private sealed class Reader(string fileName)
        {
            public IEnumerable<LogMessage> Read()
            {
                using var file = File.Open(fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(file);
                using var jsonReader = new JsonTextReader(reader);
                while (jsonReader.Read())
                {
                    if (jsonReader.TokenType == JsonToken.StartObject)
                    {
                        LogMessage? logMessage = null;
                        try { logMessage = JsonConvert.DeserializeObject<LogMessage>(JObject.Load(jsonReader).ToString()); }
                        catch { }
                        if (logMessage != null) yield return logMessage;
                    }
                }
            }
        }
    }
}
