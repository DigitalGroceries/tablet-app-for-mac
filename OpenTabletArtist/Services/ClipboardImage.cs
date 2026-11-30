using System;
using System.IO;
using System.Runtime.InteropServices;

namespace OpenTabletArtist.Services;

/// <summary>
/// Copies a raster image to the clipboard. On a Mac (Version 31; TASKS #255, from GitHub issue #126: Scribble's Copy
/// did nothing on a Mac, because only Windows and Linux had a way) the picture goes on the clipboard as a PNG, which
/// pastes into Preview, drawing apps, Mail and chat apps. On Windows it is a device-independent bitmap (CF_DIB); on
/// Linux a PNG through wl-copy or xclip. Input is top-down 32-bit BGRA (row stride = width*4); the drawing is opaque,
/// so the alpha byte is ignored by consumers.
/// </summary>
public static class ClipboardImage
{
    private const uint CF_DIB = 8;
    private const uint GMEM_MOVEABLE = 0x0002;
    private const int BI_RGB = 0;
    private const int HeaderSize = 40; // BITMAPINFOHEADER

    /// <summary>A short, platform-appropriate message to show when <see cref="CopyBgra"/> fails — on Linux
    /// the usual cause is no wl-copy/xclip/xsel, so it names what to install (#609).</summary>
    public static string FailureHint => OperatingSystem.IsLinux()
        ? "Couldn't copy. Install wl-clipboard (Wayland) or xclip / xsel (X11)."
        : "Couldn't copy the image to the clipboard.";

    /// <summary>Places the image on the clipboard. Returns false on non-Windows, bad input, or a Win32
    /// failure (the caller can surface that however it likes).</summary>
    public static bool CopyBgra(byte[] bgraTopDown, int width, int height)
    {
        if (width <= 0 || height <= 0) return false;
        int stride = width * 4;
        if (bgraTopDown.Length < (long)stride * height) return false;
        if (OperatingSystem.IsLinux()) return CopyBgraLinux(bgraTopDown, width, height);
        if (OperatingSystem.IsMacOS()) return CopyBgraMac(bgraTopDown, width, height);
        if (!OperatingSystem.IsWindows()) return false;

        int dataSize = stride * height;
        IntPtr hMem = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)(HeaderSize + dataSize));
        if (hMem == IntPtr.Zero) return false;

        IntPtr ptr = GlobalLock(hMem);
        if (ptr == IntPtr.Zero) { GlobalFree(hMem); return false; }
        try
        {
            var header = new byte[HeaderSize]; // zero-filled: XPelsPerMeter/ClrUsed/… stay 0
            BitConverter.GetBytes(HeaderSize).CopyTo(header, 0);  // biSize
            BitConverter.GetBytes(width).CopyTo(header, 4);       // biWidth
            BitConverter.GetBytes(height).CopyTo(header, 8);      // biHeight (positive → bottom-up)
            BitConverter.GetBytes((short)1).CopyTo(header, 12);   // biPlanes
            BitConverter.GetBytes((short)32).CopyTo(header, 14);  // biBitCount
            BitConverter.GetBytes(BI_RGB).CopyTo(header, 16);     // biCompression
            BitConverter.GetBytes(dataSize).CopyTo(header, 20);   // biSizeImage
            Marshal.Copy(header, 0, ptr, HeaderSize);

            // DIB rows are bottom-up; flip the top-down source.
            IntPtr pixels = ptr + HeaderSize;
            for (int y = 0; y < height; y++)
                Marshal.Copy(bgraTopDown, (height - 1 - y) * stride, pixels + y * stride, stride);
        }
        finally
        {
            GlobalUnlock(hMem);
        }

        if (!OpenClipboard(IntPtr.Zero)) { GlobalFree(hMem); return false; }
        try
        {
            EmptyClipboard();
            if (SetClipboardData(CF_DIB, hMem) == IntPtr.Zero)
            {
                GlobalFree(hMem); // SetClipboardData failed → we still own the handle
                return false;
            }
            return true; // on success the system owns hMem — must NOT free it
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>The drawing as a PNG file's bytes.</summary>
    internal static byte[] EncodePng(byte[] bgraTopDown, int width, int height)
    {
        using var bmp = new SkiaSharp.SKBitmap(width, height, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul);
        bgraTopDown.AsSpan(0, width * 4 * height).CopyTo(bmp.GetPixelSpan());
        using var data = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>The words macOS's own script runner is given to put a PNG file on the clipboard as a picture.
    /// (The app already uses the script runner for the colour palette's Photoshop colour, ColourPick.)</summary>
    internal static string MacCopyScript(string pngPath) =>
        "set the clipboard to (read (POSIX file \"" + pngPath.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\") as \u00ABclass PNGf\u00BB)";

    private static bool CopyBgraMac(byte[] bgraTopDown, int width, int height)
    {
        string path = Path.Combine(Path.GetTempPath(), "tablet-app-scribble-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            File.WriteAllBytes(path, EncodePng(bgraTopDown, width, height));
            var psi = new System.Diagnostics.ProcessStartInfo("/usr/bin/osascript")
            {
                RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-e");
            psi.ArgumentList.Add(MacCopyScript(path));
            using var proc = System.Diagnostics.Process.Start(psi);
            if (proc == null) { AppLog.Warn("Scribble Copy: macOS's script runner did not start."); return false; }
            string err = proc.StandardError.ReadToEnd();
            if (!proc.WaitForExit(5000)) { AppLog.Warn("Scribble Copy: no answer from macOS's script runner after 5 s."); return false; }
            if (proc.ExitCode == 0) return true;
            AppLog.Warn($"Scribble Copy: macOS did not take the picture (osascript {proc.ExitCode}): {err.Trim()}");
            return false;
        }
        catch (Exception ex) { AppLog.Warn($"Scribble Copy: {ex.GetType().Name}: {ex.Message}"); return false; }
        finally { try { File.Delete(path); } catch { /* a temp file; the system clears it */ } }
    }

    private static bool CopyBgraLinux(byte[] bgraTopDown, int width, int height)
    {
        // Encode as PNG via SkiaSharp and pipe to a clipboard tool.
        byte[] png = EncodePng(bgraTopDown, width, height);

        string[][] commands =
        [
            ["wl-copy", "--type", "image/png"],
            ["xclip", "-selection", "clipboard", "-target", "image/png"],
        ];
        foreach (var cmd in commands)
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(cmd[0])
                {
                    RedirectStandardInput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                for (int i = 1; i < cmd.Length; i++) psi.ArgumentList.Add(cmd[i]);
                using var proc = System.Diagnostics.Process.Start(psi);
                if (proc == null) continue;
                proc.StandardInput.BaseStream.Write(png, 0, png.Length);
                proc.StandardInput.Close();
                proc.WaitForExit(3000);
                if (proc.ExitCode == 0) return true;
            }
            catch { /* tool not installed — try next */ }
        }
        return false;
    }

    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr hMem);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalUnlock(IntPtr hMem);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr hMem);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool OpenClipboard(IntPtr hWndNewOwner);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
}
