using System;
using System.Runtime.InteropServices;

namespace OpenTabletArtist.Services;

/// <summary>Version 7: the two macOS permissions the pen needs. The daemon is started by the app, so macOS
/// credits it to the app (the responsible process): the grants belong to "Tablet App for Mac".
/// Input Monitoring lets the daemon open the tablet (IOHID). Accessibility, called "Device Control and Data
/// Access" from macOS 27, lets it post pointer events (CGEventPost); without it macOS drops them silently.</summary>
public static class MacAccessibility
{
    const string AppServices = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
    const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
    const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const uint ListenEvent = 1;          // kIOHIDRequestTypeListenEvent
    const uint Granted = 0;              // kIOHIDAccessTypeGranted

    const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    [DllImport(AppServices)] static extern bool AXIsProcessTrusted();
    [DllImport(CoreGraphics)] static extern bool CGPreflightPostEventAccess();
    [DllImport(AppServices)] static extern bool AXIsProcessTrustedWithOptions(IntPtr options);
    [DllImport(IOKit)] static extern uint IOHIDCheckAccess(uint requestType);
    [DllImport(IOKit)] static extern bool IOHIDRequestAccess(uint requestType);
    [DllImport(CF)] static extern IntPtr CFDictionaryCreate(IntPtr alloc, IntPtr[] keys, IntPtr[] values, nint count, IntPtr keyCb, IntPtr valueCb);
    [DllImport(CF)] static extern void CFRelease(IntPtr cf);

    /// <summary>True off macOS, or when the grant is there.</summary>
    public static bool IsTrusted()
    {
        if (!OperatingSystem.IsMacOS()) return true;
        try { return AXIsProcessTrusted(); } catch (Exception) { return true; }
    }

    /// <summary>True off macOS, or when Input Monitoring is granted.</summary>
    public static bool CanReadPen()
    {
        if (!OperatingSystem.IsMacOS()) return true;
        try { return IOHIDCheckAccess(ListenEvent) == Granted; } catch (Exception) { return true; }
    }

    /// <summary>Shows the system Input Monitoring prompt (only the first time macOS will show it).</summary>
    public static void RequestReadPen()
    {
        if (!OperatingSystem.IsMacOS()) return;
        try { IOHIDRequestAccess(ListenEvent); } catch (Exception ex) { AppLog.Warn("Input Monitoring request failed.", ex); }
    }

    /// <summary>Shows the system Accessibility prompt (AXIsProcessTrustedWithOptions, prompt = true).</summary>
    public static void RequestMovePointer()
    {
        if (!OperatingSystem.IsMacOS()) return;
        try
        {
            var ax = NativeLibrary.Load(AppServices);
            var cf = NativeLibrary.Load(CF);
            var key = Marshal.ReadIntPtr(NativeLibrary.GetExport(ax, "kAXTrustedCheckOptionPrompt"));
            var yes = Marshal.ReadIntPtr(NativeLibrary.GetExport(cf, "kCFBooleanTrue"));
            var dict = CFDictionaryCreate(IntPtr.Zero, new[] { key }, new[] { yes }, 1,
                NativeLibrary.GetExport(cf, "kCFTypeDictionaryKeyCallBacks"),
                NativeLibrary.GetExport(cf, "kCFTypeDictionaryValueCallBacks"));
            AXIsProcessTrustedWithOptions(dict);
            CFRelease(dict);
        }
        catch (Exception ex) { AppLog.Warn("Accessibility request failed.", ex); }
    }

    /// <summary>The name macOS uses for the list that lets the pen move the pointer: "Accessibility", renamed
    /// "Device Control and Data Access" in macOS 27, then moved to "System &amp; App Protection Override" in 27.3 (#143).</summary>
    public static string PointerPaneName(int macMajor, int macMinor = 0) =>
        IsOverridePage(macMajor, macMinor) ? "System & App Protection Override"
        : macMajor >= 27 ? "Device Control and Data Access" : "Accessibility";

    public static string PointerPaneName() => PointerPaneName(Environment.OSVersion.Version.Major, Environment.OSVersion.Version.Minor);

    // ---------- #143, V36 item 26: macOS 27.3 System & App Protection Override ----------

    /// <summary>macOS 27.3 and later: pointer control moved to System &amp; App Protection Override, which can limit
    /// the app to chosen apps. Then AXIsProcessTrusted still reads true, but posting the pen's input to other apps
    /// fails (MockTab 0.6.3, TabletManager.swift). The full grant is the one that lets us post events.</summary>
    public static bool IsOverridePage(int macMajor, int macMinor) => (macMajor, macMinor).CompareTo((27, 3)) >= 0;

    static bool IsOverridePage() => OperatingSystem.IsMacOS() && IsOverridePage(Environment.OSVersion.Version.Major, Environment.OSVersion.Version.Minor);

    /// <summary>Pure: the three states from the two macOS answers. Before 27.3, being trusted is enough.</summary>
    public static PointerGrant Classify(bool trusted, bool canPost, bool overridePage) =>
        !trusted ? PointerGrant.Missing
        : !overridePage || canPost ? PointerGrant.Full
        : PointerGrant.ChosenAppsOnly;

    /// <summary>This process's answer. macOS keeps a process's launch-time answer, so after a grant during the
    /// run use <see cref="FreshPointerGrant"/>.</summary>
    public static PointerGrant PointerGrantNow()
    {
        if (!OperatingSystem.IsMacOS()) return PointerGrant.Full;
        try { return Classify(AXIsProcessTrusted(), CGPreflightPostEventAccess(), IsOverridePage()); }
        catch (Exception) { return PointerGrant.Full; }
    }

    /// <summary>Argument that makes a copy of the app report its permissions in its exit code and quit, before any
    /// UI and before the single-instance guard (as MockTab's --check-permissions).</summary>
    public const string CheckPermissionsArgument = "--check-permissions";

    /// <summary>Exit code for <see cref="CheckPermissionsArgument"/>: bit 0 posting allowed, bit 1 Input Monitoring
    /// granted, bit 2 AXIsProcessTrusted. Bit 3 is always set, so 0 can't be mistaken for an answer.</summary>
    public static int PermissionBits()
    {
        int bits = 8;
        try { if (CGPreflightPostEventAccess()) bits |= 1; } catch (Exception) { }
        try { if (IOHIDCheckAccess(ListenEvent) == Granted) bits |= 2; } catch (Exception) { }
        try { if (AXIsProcessTrusted()) bits |= 4; } catch (Exception) { }
        return bits;
    }

    /// <summary>Pure: reads <see cref="PermissionBits"/>. Null when the code isn't an answer.</summary>
    public static (bool posting, bool reading, bool trusted)? DecodePermissionBits(int code) =>
        code < 8 || code > 15 ? null : ((code & 1) != 0, (code & 2) != 0, (code & 4) != 0);

    /// <summary>The answer of a fresh copy of the app (see <see cref="CheckPermissionsArgument"/>), so a grant made
    /// while the app runs counts. Falls back to this process's answer. Never throws. Blocks up to 5 s: call off the
    /// UI thread.</summary>
    public static (PointerGrant grant, bool fresh) FreshPointerGrant()
    {
        if (!OperatingSystem.IsMacOS()) return (PointerGrant.Full, false);
        // A test run starts no other program (24 Dec 2026, item 56): there the "app" is the test host, which only answers
        // "unknown option: --check-permissions".
        if (ScreenMasks.IsTestRun()) return (PointerGrantNow(), false);
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, CheckPermissionsArgument)
                    { UseShellExecute = false, CreateNoWindow = true });
                if (p != null && p.WaitForExit(5000) && DecodePermissionBits(p.ExitCode) is { } a)
                    return (Classify(a.trusted, a.posting, IsOverridePage()), true);
                if (p != null && !p.HasExited) { try { p.Kill(); } catch (Exception) { } }
            }
        }
        catch (Exception ex) { AppLog.Warn("Fresh permission check failed.", ex); }
        return (PointerGrantNow(), false);
    }

    public static string MissingText => $"The pen can't move the pointer yet. Allow Tablet App for Mac in {PointerPaneName()}, then restart the app.";
}

/// <summary>#143: may the pen move the pointer? On macOS 27.3 a grant can be limited to chosen apps.</summary>
public enum PointerGrant
{
    Missing,
    /// <summary>macOS 27.3+: System &amp; App Protection Override allows only the chosen apps (the default "Choose Apps").</summary>
    ChosenAppsOnly,
    Full,
}
