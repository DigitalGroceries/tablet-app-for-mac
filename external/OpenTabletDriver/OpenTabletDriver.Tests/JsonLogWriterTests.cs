using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using OpenTabletDriver.Desktop.RPC;
using OpenTabletDriver.Plugin.Logging;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>Hard limits on the driver's log file (user report 24 Dec 2026, decided with Grok Bot).</summary>
    public class JsonLogWriterTests
    {
        private static LogMessage L(int i) => new() { Group = "T", Message = "line " + i + " " + new string('x', 100) };

        [Fact]
        public async Task A_full_file_is_closed_and_a_new_one_started_each_a_whole_json_list()
        {
            var dir = Directory.CreateTempSubdirectory("otdlogw").FullName;
            int n = 0;
            var writer = new JsonLogWriter(() => Path.Combine(dir, $"{n++}.log.json"), maxBytes: 4000);
            for (int i = 0; i < 200; i++) writer.Write(L(i));
            await writer.CompleteAsync();
            var files = Directory.GetFiles(dir).OrderBy(f => int.Parse(Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(f)))).ToArray();
            Assert.True(files.Length > 3);
            int total = 0;
            foreach (var f in files)
            {
                Assert.True(new FileInfo(f).Length < 4000 + 1000, $"{f} is {new FileInfo(f).Length} bytes");
                var text = File.ReadAllText(f).Trim();
                var arr = JArray.Parse(text.Replace(",\n]", "\n]").Replace(",\r\n]", "\r\n]"));
                total += arr.Count;
            }
            Assert.Equal(200, total);
            writer.Dispose();
        }

        [Fact]
        public async Task At_most_the_limit_waits_and_a_note_says_how_many_were_dropped()
        {
            var dir = Directory.CreateTempSubdirectory("otdlogw").FullName;
            var writer = new JsonLogWriter(() => Path.Combine(dir, "a.log.json"), maxQueue: 10, start: false);
            for (int i = 0; i < 100; i++) writer.Write(L(i));
            writer.Start();
            await writer.CompleteAsync();
            var text = File.ReadAllText(Path.Combine(dir, "a.log.json"));
            Assert.Contains("90 log lines were dropped", text);
            Assert.Contains("line 99 ", text);
            Assert.DoesNotContain("line 0 ", text);
            writer.Dispose();
        }
    }
}
