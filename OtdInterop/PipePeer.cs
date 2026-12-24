using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace OtdInterop;

/// <summary>
/// The process on the other end of a connected pipe, on macOS and Linux. There .NET's named pipe is a
/// Unix domain socket and the pipe handle is that socket, so the kernel can name the peer:
/// LOCAL_PEERPID on macOS (sys/un.h: SOL_LOCAL 0, LOCAL_PEERPID 0x002), SO_PEERCRED on Linux.
/// User report 24 Dec 2026: without it the app could not tell which driver it was connected to on a
/// Mac, so quitting never stopped its own driver.
/// </summary>
public static class PipePeer
{
    public static int? ProcessId(SafePipeHandle? handle)
    {
        if (handle == null || handle.IsInvalid || handle.IsClosed) return null;
        bool added = false;
        try
        {
            handle.DangerousAddRef(ref added);
            int fd = checked((int)handle.DangerousGetHandle());
            if (OperatingSystem.IsMacOS())
            {
                int pid = 0; uint len = sizeof(int);
                return MacGetSockOpt(fd, 0, 0x002, ref pid, ref len) == 0 && pid > 0 ? pid : null;
            }
            if (OperatingSystem.IsLinux())
            {
                var cred = new UCred(); uint len = (uint)Marshal.SizeOf<UCred>();
                return LinuxGetSockOpt(fd, 1, 17, ref cred, ref len) == 0 && cred.Pid > 0 ? cred.Pid : null;
            }
            return null;
        }
        catch (Exception) { return null; }
        finally { if (added) handle.DangerousRelease(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UCred { public int Pid; public uint Uid; public uint Gid; }

    [DllImport("/usr/lib/libSystem.dylib", EntryPoint = "getsockopt", SetLastError = true)]
    private static extern int MacGetSockOpt(int socket, int level, int optionName, ref int value, ref uint length);

    [DllImport("libc", EntryPoint = "getsockopt", SetLastError = true)]
    private static extern int LinuxGetSockOpt(int socket, int level, int optionName, ref UCred value, ref uint length);
}
