using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using OpenTabletArtist.Domain;

namespace OpenTabletArtist.Services;

/// <summary>A test run never stops a program on the owner's Mac (24 Dec 2026: the owner's real tablet driver,
/// /Applications/Tablet App for Mac.app/.../OpenTabletDriver.Daemon, got SIGTERM at 08:55 and 09:32 while the screen-test
/// suite ran, so his pen stopped until he restarted the app). In a test run (<see cref="ScreenMasks.IsTestRun"/>) a
/// process is protected when it is a driver, lives in /Applications, or its path can't be read; the stop request is only
/// recorded in <see cref="Refused"/>. Outside test runs nothing changes.</summary>
public static class TestRunProcessGuard
{
    /// <summary>Process ids a test run asked to stop but that were left alone (for tests).</summary>
    public static readonly ConcurrentQueue<int> Refused = new();

    [DllImport("/usr/lib/libSystem.dylib")]
    static extern int proc_pidpath(int pid, byte[] buffer, uint size);

    static string? PathOf(int pid)
    {
        if (!OperatingSystem.IsMacOS()) return null;
        try
        {
            var buf = new byte[4096];
            int n = proc_pidpath(pid, buf, (uint)buf.Length);
            return n > 0 ? Encoding.UTF8.GetString(buf, 0, n) : null;
        }
        catch { return null; }
    }

    /// <summary>Pure: is a process at <paramref name="path"/> off limits to a test run?</summary>
    public static bool IsProtectedPath(string? path) =>
        string.IsNullOrEmpty(path)
        || path.StartsWith("/Applications/", StringComparison.Ordinal)
        || path.EndsWith("/" + DaemonExePaths.DaemonExeName, StringComparison.Ordinal);

    /// <summary>True when this is a test run and <paramref name="pid"/> must not be signalled; then it is recorded.</summary>
    public static bool RefuseInTestRun(int pid)
    {
        if (!ScreenMasks.IsTestRun() || pid == Environment.ProcessId) return false;
        if (!IsProtectedPath(PathOf(pid))) return false;
        Refused.Enqueue(pid);
        return true;
    }
}
