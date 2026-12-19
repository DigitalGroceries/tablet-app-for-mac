using System;
using System.Runtime.InteropServices;

namespace OpenTabletArtist.Services;

/// <summary>
/// V35 3a7 test A9 (Digital Groceries, 19 Dec 2026: "When I choose app the tablet app still shows «No app chosen yet»"): "Choose app…"
/// shows macOS's own open panel (+[NSOpenPanel openPanel]), asked for apps only (UTType com.apple.application-bundle, an app shown as
/// one item, not as its folder), starting in /Applications, one choice. Avalonia's picker can't be used for this: an .app is a folder
/// on disk, and it keeps only files from the panel's answer. Every selector is in <see cref="ObjCSelectors"/> and checked with
/// <see cref="ObjCGuard.RespondsTo"/> before it is sent. Null off macOS (and in tests, through <see cref="Override"/>).
/// </summary>
public static class MacAppPicker
{
    /// <summary>The panel's answer: <see cref="Ran"/> false when it could not be shown; <see cref="Path"/> null when closed without a choice.</summary>
    public readonly record struct Result(bool Ran, string? Path);

    /// <summary>Tests replace the panel (title → result).</summary>
    internal static Func<string, Result?>? Override { get; set; }

    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send0(IntPtr obj, IntPtr sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendObj(IntPtr obj, IntPtr sel, IntPtr a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern void SendBool(IntPtr obj, IntPtr sel, [MarshalAs(UnmanagedType.I1)] bool a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint SendNInt(IntPtr obj, IntPtr sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendUtf8(IntPtr obj, IntPtr sel, [MarshalAs(UnmanagedType.LPUTF8Str)] string s);
    private const nint ModalResponseOk = 1;   // NSModalResponseOK
    private static bool _loaded;

    /// <summary>Show the panel on the UI (main) thread and wait for the choice. Null off macOS.</summary>
    public static Result? Pick(string title)
    {
        if (Override != null) return Override(title);
        if (!OperatingSystem.IsMacOS() || ScreenMasks.IsTestRun()) return null;   // never a real modal panel in a test run
        try { return Show(title); }
        catch (Exception ex) { AppLog.Warn("Choose app: macOS's open panel failed.", ex); return new Result(false, null); }
    }

    private static Result Show(string title)
    {
        if (!_loaded)
        {
            NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
            NativeLibrary.Load("/System/Library/Frameworks/UniformTypeIdentifiers.framework/UniformTypeIdentifiers");
            _loaded = true;
        }
        var panelClass = ObjCGuard.Class("NSOpenPanel");
        if (!ObjCGuard.RespondsTo(panelClass, ObjCSelectors.OpenPanel)) return new Result(false, null);
        var panel = Send0(panelClass, ObjCGuard.Sel(ObjCSelectors.OpenPanel));
        if (panel == IntPtr.Zero) return new Result(false, null);
        foreach (var sel in new[] { ObjCSelectors.SetCanChooseFiles, ObjCSelectors.SetCanChooseDirectories, ObjCSelectors.SetAllowsMultipleSelection,
                     ObjCSelectors.SetTreatsFilePackagesAsDirectories, ObjCSelectors.RunModal, ObjCSelectors.Urls })
            if (!ObjCGuard.RespondsTo(panel, sel)) return new Result(false, null);

        SendBool(panel, ObjCGuard.Sel(ObjCSelectors.SetCanChooseFiles), true);
        SendBool(panel, ObjCGuard.Sel(ObjCSelectors.SetCanChooseDirectories), false);
        SendBool(panel, ObjCGuard.Sel(ObjCSelectors.SetAllowsMultipleSelection), false);
        SendBool(panel, ObjCGuard.Sel(ObjCSelectors.SetTreatsFilePackagesAsDirectories), false);

        var nsString = ObjCGuard.Class("NSString");
        IntPtr Str(string s) => SendUtf8(nsString, ObjCGuard.Sel(ObjCSelectors.StringWithUtf8String), s);

        // Apps only. Without the type the panel would offer every file; the choice is still checked (IsApp) afterwards.
        var utType = ObjCGuard.Class("UTType");
        var nsArray = ObjCGuard.Class("NSArray");
        if (ObjCGuard.RespondsTo(utType, ObjCSelectors.TypeWithIdentifier) && ObjCGuard.RespondsTo(nsArray, ObjCSelectors.ArrayWithObject)
            && ObjCGuard.RespondsTo(panel, ObjCSelectors.SetAllowedContentTypes))
        {
            var appType = SendObj(utType, ObjCGuard.Sel(ObjCSelectors.TypeWithIdentifier), Str("com.apple.application-bundle"));
            if (appType != IntPtr.Zero)
                SendObj(panel, ObjCGuard.Sel(ObjCSelectors.SetAllowedContentTypes), SendObj(nsArray, ObjCGuard.Sel(ObjCSelectors.ArrayWithObject), appType));
        }
        var nsUrl = ObjCGuard.Class("NSURL");
        if (ObjCGuard.RespondsTo(nsUrl, ObjCSelectors.FileUrlWithPath) && ObjCGuard.RespondsTo(panel, ObjCSelectors.SetDirectoryUrl))
            SendObj(panel, ObjCGuard.Sel(ObjCSelectors.SetDirectoryUrl), SendObj(nsUrl, ObjCGuard.Sel(ObjCSelectors.FileUrlWithPath), Str("/Applications")));
        if (ObjCGuard.RespondsTo(panel, ObjCSelectors.SetMessage))
            SendObj(panel, ObjCGuard.Sel(ObjCSelectors.SetMessage), Str(title));

        var response = SendNInt(panel, ObjCGuard.Sel(ObjCSelectors.RunModal));
        if (response != ModalResponseOk) return new Result(true, null);
        var urls = Send0(panel, ObjCGuard.Sel(ObjCSelectors.Urls));
        if (urls == IntPtr.Zero || !ObjCGuard.RespondsTo(urls, ObjCSelectors.FirstObject)) return new Result(true, null);
        var url = Send0(urls, ObjCGuard.Sel(ObjCSelectors.FirstObject));
        if (url == IntPtr.Zero || !ObjCGuard.RespondsTo(url, ObjCSelectors.Path)) return new Result(true, null);
        var path = Send0(url, ObjCGuard.Sel(ObjCSelectors.Path));
        if (path == IntPtr.Zero || !ObjCGuard.RespondsTo(path, ObjCSelectors.Utf8String)) return new Result(true, null);
        var p = Send0(path, ObjCGuard.Sel(ObjCSelectors.Utf8String));
        return new Result(true, p == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(p));
    }
}
