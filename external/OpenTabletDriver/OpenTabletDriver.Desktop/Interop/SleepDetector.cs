using System;
using System.Threading;
using System.Threading.Tasks;

namespace OpenTabletDriver.Desktop.Interop
{
    public interface ISleepDetector
    {
        event Action Slept;
    }

    public class SleepDetector : ISleepDetector
    {
        private readonly object sync = new();
        private Task? task;
        private CancellationTokenSource? cts;
        private event Action? slept;

        public event Action Slept
        {
            add
            {
                if (slept == null)
                {
                    Start();
                }

                slept += value;
            }

            remove
            {
                slept -= value;

                if (slept == null)
                {
                    Stop();
                }
            }
        }

        private void Start()
        {
            lock (sync)
            {
                if (task != null)
                    return;

                cts = new();
                task = DetectionLoop(cts.Token);
            }
        }

        private void Stop()
        {
            lock (sync)
            {
                if (task == null)
                    return;

                cts!.Cancel();
#pragma warning disable VSTHRD002
                task.Wait();
#pragma warning restore VSTHRD002

                cts.Dispose();
                cts = null;
                task = null;
            }
        }

        private async Task DetectionLoop(CancellationToken ct)
        {
            var prev = DateTime.UtcNow;
            var awake = System.Diagnostics.Stopwatch.StartNew();
            var prevAwake = TimeSpan.Zero;
            while (!ct.IsCancellationRequested)
            {
                var elapsed = DateTime.UtcNow;
                var nowAwake = awake.Elapsed;

                if (IsSleep(elapsed - prev, nowAwake - prevAwake, OperatingSystem.IsWindows()))
                    slept?.Invoke();

                prev = elapsed;
                prevAwake = nowAwake;

                await Task.Delay(1000, ct);
            }
        }

        /// <summary>
        /// Whether a gap between two checks was the computer sleeping. Old rule: more than 8 s of wall
        /// clock. But a driver too busy to run this loop also leaves an 8 s gap, and each false "Sleep
        /// detected" re-detects the tablets, which makes it busier (user report 24 Dec 2026, macOS).
        /// On macOS and Linux the Stopwatch clock stops while the computer sleeps (CLOCK_UPTIME_RAW /
        /// CLOCK_MONOTONIC, dotnet/runtime src/native/minipal/time.c), so a real sleep shows as wall
        /// time the awake clock did not see. Windows keeps the old rule (its clock keeps counting).
        /// </summary>
        public static bool IsSleep(TimeSpan wall, TimeSpan awake, bool isWindows)
        {
            if (wall <= TimeSpan.FromSeconds(8)) return false;
            return isWindows || wall - awake >= TimeSpan.FromSeconds(5);
        }
    }
}
