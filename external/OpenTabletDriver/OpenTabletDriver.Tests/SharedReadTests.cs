using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenTabletDriver.Desktop.RPC;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>User report 24 Dec 2026: GetCurrentLog reads overlapped and burned several cores.</summary>
    public class SharedReadTests
    {
        [Fact]
        public async Task Reads_at_the_same_time_share_one_read()
        {
            int reads = 0;
            using var gate = new ManualResetEventSlim();
            var shared = new SharedRead<int>(() => { Interlocked.Increment(ref reads); gate.Wait(5000); return 42; });
            var calls = Enumerable.Range(0, 4).Select(_ => shared.Run()).ToArray();
            gate.Set();
            Assert.All(await Task.WhenAll(calls), v => Assert.Equal(42, v));
            Assert.Equal(1, reads);
            Assert.Equal(42, await shared.Run());   // a later call reads again (the log has grown)
            Assert.Equal(2, reads);
        }
    }
}
