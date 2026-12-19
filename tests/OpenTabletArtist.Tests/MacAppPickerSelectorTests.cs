using System;
using System.Runtime.InteropServices;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V35 3a7 test A9: every class and selector MacAppPicker sends exists on this Mac (checked without opening any panel), so
/// "Choose app…" can't crash on a name macOS doesn't know (build P's lesson).</summary>
public class MacAppPickerSelectorTests
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC)] private static extern IntPtr objc_getClass(string name);
    [DllImport(ObjC)] private static extern IntPtr object_getClass(IntPtr obj);
    [DllImport(ObjC)] private static extern IntPtr sel_registerName(string name);
    [DllImport(ObjC)] [return: MarshalAs(UnmanagedType.I1)] private static extern bool class_respondsToSelector(IntPtr cls, IntPtr sel);

    [Fact]
    public void Every_class_and_selector_exists()
    {
        if (!OperatingSystem.IsMacOS()) return;
        NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
        NativeLibrary.Load("/System/Library/Frameworks/UniformTypeIdentifiers.framework/UniformTypeIdentifiers");
        bool ClassMethod(string cls, string sel) => class_respondsToSelector(object_getClass(objc_getClass(cls)), sel_registerName(sel));
        bool InstanceMethod(string cls, string sel) => class_respondsToSelector(objc_getClass(cls), sel_registerName(sel));

        Assert.True(ClassMethod("NSOpenPanel", ObjCSelectors.OpenPanel));
        Assert.True(ClassMethod("UTType", ObjCSelectors.TypeWithIdentifier));
        Assert.True(ClassMethod("NSArray", ObjCSelectors.ArrayWithObject));
        Assert.True(ClassMethod("NSURL", ObjCSelectors.FileUrlWithPath));
        Assert.True(ClassMethod("NSString", ObjCSelectors.StringWithUtf8String));
        foreach (var sel in new[] { ObjCSelectors.SetCanChooseFiles, ObjCSelectors.SetCanChooseDirectories, ObjCSelectors.SetAllowsMultipleSelection,
                     ObjCSelectors.SetTreatsFilePackagesAsDirectories, ObjCSelectors.SetAllowedContentTypes, ObjCSelectors.SetDirectoryUrl,
                     ObjCSelectors.SetMessage, ObjCSelectors.RunModal, ObjCSelectors.Urls })
            Assert.True(InstanceMethod("NSOpenPanel", sel), sel);
        Assert.True(InstanceMethod("NSArray", ObjCSelectors.FirstObject));
        Assert.True(InstanceMethod("NSURL", ObjCSelectors.Path));
        Assert.True(InstanceMethod("NSString", ObjCSelectors.Utf8String));
    }
}
