using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;

namespace OpenTabletArtist.Services;

/// <summary>
/// V33 #278 (Digital Groceries, 2 Dec 2026, Version 33 test build 1: "the Applications row does not show the applications icons and
/// instead shows the same generic image for all of them"): an application's own icon, as a PNG, the way the Finder shows it. macOS gives
/// it for any app on request: +[NSWorkspace sharedWorkspace] -iconForFile: on the app's path (the one saved with the tile, else the one
/// macOS finds for its bundle id with -URLForApplicationWithBundleIdentifier:). The icon is drawn at <see cref="Pixels"/> square and
/// turned into PNG bytes (-CGImageForProposedRect:context:hints:, NSBitmapImageRep -initWithCGImage:,
/// -representationUsingType:properties:). Kept in memory per bundle id for the app's life. Off macOS, or whenever macOS gives nothing,
/// the answer is null and the tile keeps its drawn placeholder. Every selector is in <see cref="ObjCSelectors"/> and checked with
/// <see cref="ObjCGuard.RespondsTo"/> before it is sent.
/// </summary>
public static class MacAppIcon
{
    /// <summary>The icon's size in pixels: twice the tile's 32 points, so it is sharp on a Retina screen.</summary>
    public const int Pixels = 64;

    /// <summary>Tests replace this (bundle id, app path) → PNG bytes; the app uses macOS.</summary>
    internal static Func<string, string, byte[]?> Source { get; set; } = FromMacOS;

    private static readonly ConcurrentDictionary<string, byte[]?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The PNG of the app's icon, or null. Never throws.</summary>
    public static byte[]? Png(string bundleId, string? appPath)
    {
        if (string.IsNullOrWhiteSpace(bundleId)) return null;
        return Cache.GetOrAdd(bundleId, id =>
        {
            try { return Source(id, appPath ?? ""); }
            catch (Exception ex) { AppLog.Warn($"Application row: no icon for {id}.", ex); return null; }
        });
    }

    internal static void ClearCacheForTests() => Cache.Clear();

    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send0(IntPtr obj, IntPtr sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendObj(IntPtr obj, IntPtr sel, IntPtr a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendObj2(IntPtr obj, IntPtr sel, IntPtr a, IntPtr b);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendObj3(IntPtr obj, IntPtr sel, IntPtr a, IntPtr b, IntPtr c);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendNUIntObj(IntPtr obj, IntPtr sel, nuint a, IntPtr b);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nuint SendNUInt(IntPtr obj, IntPtr sel);
    // -setSize: takes an NSSize (two doubles): on Apple silicon a struct of two doubles is passed in two float registers, as two doubles are.
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern void SendSize(IntPtr obj, IntPtr sel, double w, double h);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendUtf8(IntPtr obj, IntPtr sel, [MarshalAs(UnmanagedType.LPUTF8Str)] string s);
    private const nuint PngFileType = 4;   // NSBitmapImageFileTypePNG
    private static bool _appKitLoaded;

    private static byte[]? FromMacOS(string bundleId, string appPath)
    {
        if (!OperatingSystem.IsMacOS()) return null;
        if (!_appKitLoaded) { NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit"); _appKitLoaded = true; }
        var ws = ObjCGuard.Class("NSWorkspace");
        if (!ObjCGuard.RespondsTo(ws, ObjCSelectors.SharedWorkspace)) return null;
        var shared = Send0(ws, ObjCGuard.Sel(ObjCSelectors.SharedWorkspace));
        var nsString = ObjCGuard.Class("NSString");
        if (shared == IntPtr.Zero || !ObjCGuard.RespondsTo(nsString, ObjCSelectors.StringWithUtf8String)) return null;

        string path = appPath;
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
        {
            path = "";
            if (ObjCGuard.RespondsTo(shared, ObjCSelectors.UrlForApplicationWithBundleIdentifier))
            {
                var id = SendUtf8(nsString, ObjCGuard.Sel(ObjCSelectors.StringWithUtf8String), bundleId);
                var url = SendObj(shared, ObjCGuard.Sel(ObjCSelectors.UrlForApplicationWithBundleIdentifier), id);
                if (url != IntPtr.Zero && ObjCGuard.RespondsTo(url, ObjCSelectors.Path))
                    path = Utf8(Send0(url, ObjCGuard.Sel(ObjCSelectors.Path))) ?? "";
            }
            if (path.Length == 0) return null;
        }
        if (!ObjCGuard.RespondsTo(shared, ObjCSelectors.IconForFile)) return null;
        var image = SendObj(shared, ObjCGuard.Sel(ObjCSelectors.IconForFile),
            SendUtf8(nsString, ObjCGuard.Sel(ObjCSelectors.StringWithUtf8String), path));
        if (image == IntPtr.Zero || !ObjCGuard.RespondsTo(image, ObjCSelectors.SetSize)
            || !ObjCGuard.RespondsTo(image, ObjCSelectors.CgImageForProposedRect)) return null;
        SendSize(image, ObjCGuard.Sel(ObjCSelectors.SetSize), Pixels, Pixels);
        var cg = SendObj3(image, ObjCGuard.Sel(ObjCSelectors.CgImageForProposedRect), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (cg == IntPtr.Zero) return null;

        var repClass = ObjCGuard.Class("NSBitmapImageRep");
        if (!ObjCGuard.RespondsTo(repClass, ObjCSelectors.Alloc)) return null;
        var rep = Send0(repClass, ObjCGuard.Sel(ObjCSelectors.Alloc));
        if (rep == IntPtr.Zero || !ObjCGuard.RespondsTo(rep, ObjCSelectors.InitWithCgImage)) return null;
        rep = SendObj(rep, ObjCGuard.Sel(ObjCSelectors.InitWithCgImage), cg);
        if (rep == IntPtr.Zero) return null;
        try
        {
            var dictClass = ObjCGuard.Class("NSDictionary");
            if (!ObjCGuard.RespondsTo(dictClass, ObjCSelectors.Dictionary) || !ObjCGuard.RespondsTo(rep, ObjCSelectors.RepresentationUsingType))
                return null;
            var props = Send0(dictClass, ObjCGuard.Sel(ObjCSelectors.Dictionary));
            var data = SendNUIntObj(rep, ObjCGuard.Sel(ObjCSelectors.RepresentationUsingType), PngFileType, props);
            if (data == IntPtr.Zero || !ObjCGuard.RespondsTo(data, ObjCSelectors.Length) || !ObjCGuard.RespondsTo(data, ObjCSelectors.Bytes))
                return null;
            int length = checked((int)SendNUInt(data, ObjCGuard.Sel(ObjCSelectors.Length)));
            var bytes = Send0(data, ObjCGuard.Sel(ObjCSelectors.Bytes));
            if (length <= 0 || bytes == IntPtr.Zero) return null;
            var png = new byte[length];
            Marshal.Copy(bytes, png, 0, length);
            return png;
        }
        finally
        {
            if (ObjCGuard.RespondsTo(rep, ObjCSelectors.Release)) Send0(rep, ObjCGuard.Sel(ObjCSelectors.Release));   // alloc/init: ours to release
        }
    }

    private static string? Utf8(IntPtr nsString)
    {
        if (nsString == IntPtr.Zero || !ObjCGuard.RespondsTo(nsString, ObjCSelectors.Utf8String)) return null;
        var p = Send0(nsString, ObjCGuard.Sel(ObjCSelectors.Utf8String));
        return p == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(p);
    }
}
