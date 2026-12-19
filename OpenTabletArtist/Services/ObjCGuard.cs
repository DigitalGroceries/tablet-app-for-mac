using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace OpenTabletArtist.Services;

/// <summary>Build Q: every Objective-C selector the app sends, by its real ObjC name. Build P crashed on launch
/// (doesNotRecognizeSelector) by sending "mainApp" — that is the Swift name; the ObjC class method is
/// +[SMAppService mainAppService]. Tests check this table so a Swift-only name can't slip in again.</summary>
public static class ObjCSelectors
{
    public const string MainAppService = "mainAppService";
    public const string Status = "status";
    public const string Register = "registerAndReturnError:";
    public const string Unregister = "unregisterAndReturnError:";
    public const string LocalizedDescription = "localizedDescription";
    public const string Utf8String = "UTF8String";
    public const string SetIgnoresMouseEvents = "setIgnoresMouseEvents:";
    public const string SetCollectionBehavior = "setCollectionBehavior:";
    public const string Window = "window";
    public const string SetLevel = "setLevel:";
    public const string Screen = "screen";
    public const string Frame = "frame";
    public const string SetFrameDisplay = "setFrame:display:";
    public const string AgentServiceWithPlistName = "agentServiceWithPlistName:";
    public const string StringWithUtf8String = "stringWithUTF8String:";
    // Version 7 test 9: Dock hide while only the pen menu-bar icon is showing.
    public const string SharedApplication = "sharedApplication";
    public const string SetActivationPolicy = "setActivationPolicy:";
    // TASKS #54: the radial menu takes mouse clicks without taking the keyboard from the app underneath.
    public const string SetPreventsActivation = "_setPreventsActivation:";
    public const string SharedWorkspace = "sharedWorkspace";
    public const string FrontmostApplication = "frontmostApplication";
    public const string ProcessIdentifier = "processIdentifier";
    public const string RunningApplicationWithPid = "runningApplicationWithProcessIdentifier:";
    public const string ActivateWithOptions = "activateWithOptions:";
    public const string IsActive = "isActive";
    // v27: the radial menu window must be a non-opaque, clear-backed NSWindow so work behind shows through.
    public const string SetOpaque = "setOpaque:";
    public const string SetBackgroundColor = "setBackgroundColor:";
    public const string ClearColor = "clearColor";
    // V29 #176: the Mac's own window drag started with the press macOS is handling now; the window's real frame.
    public const string CurrentEvent = "currentEvent";
    public const string Type = "type";
    public const string Timestamp = "timestamp";
    public const string PerformWindowDragWithEvent = "performWindowDragWithEvent:";
    public const string Screens = "screens";
    public const string FirstObject = "firstObject";
    public const string IsKeyWindow = "isKeyWindow";
    public const string SetMovable = "setMovable:";
    public const string SetMovableByWindowBackground = "setMovableByWindowBackground:";
    // V33 #278: each application's own icon on the Application row (MacAppIcon).
    public const string UrlForApplicationWithBundleIdentifier = "URLForApplicationWithBundleIdentifier:";
    public const string Path = "path";
    public const string IconForFile = "iconForFile:";
    public const string SetSize = "setSize:";
    public const string CgImageForProposedRect = "CGImageForProposedRect:context:hints:";
    public const string Alloc = "alloc";
    public const string InitWithCgImage = "initWithCGImage:";
    public const string Dictionary = "dictionary";
    public const string RepresentationUsingType = "representationUsingType:properties:";
    public const string Length = "length";
    public const string Bytes = "bytes";
    public const string Release = "release";
    // V35 3a7 test A9: "Choose app…" asks macOS's own open panel for an app (MacAppPicker); Avalonia's picker drops an app, which is a folder.
    public const string OpenPanel = "openPanel";
    public const string SetCanChooseFiles = "setCanChooseFiles:";
    public const string SetCanChooseDirectories = "setCanChooseDirectories:";
    public const string SetAllowsMultipleSelection = "setAllowsMultipleSelection:";
    public const string SetTreatsFilePackagesAsDirectories = "setTreatsFilePackagesAsDirectories:";
    public const string TypeWithIdentifier = "typeWithIdentifier:";
    public const string ArrayWithObject = "arrayWithObject:";
    public const string SetAllowedContentTypes = "setAllowedContentTypes:";
    public const string FileUrlWithPath = "fileURLWithPath:";
    public const string SetDirectoryUrl = "setDirectoryURL:";
    public const string SetMessage = "setMessage:";
    public const string RunModal = "runModal";
    public const string Urls = "URLs";

    public static IReadOnlyList<string> All { get; } = new[]
    {
        MainAppService, Status, Register, Unregister, LocalizedDescription, Utf8String, SetIgnoresMouseEvents,
        SetCollectionBehavior, Window, SetLevel, Screen, Frame, SetFrameDisplay, AgentServiceWithPlistName, StringWithUtf8String,
        SharedApplication, SetActivationPolicy,
        SetPreventsActivation, SharedWorkspace, FrontmostApplication, ProcessIdentifier, RunningApplicationWithPid,
        ActivateWithOptions, IsActive,
        SetOpaque, SetBackgroundColor, ClearColor,
        CurrentEvent, Type, Timestamp, PerformWindowDragWithEvent, Screens, FirstObject, IsKeyWindow,
        SetMovable, SetMovableByWindowBackground,
        UrlForApplicationWithBundleIdentifier, Path, IconForFile, SetSize, CgImageForProposedRect, Alloc, InitWithCgImage, Dictionary,
        RepresentationUsingType, Length, Bytes, Release,
        OpenPanel, SetCanChooseFiles, SetCanChooseDirectories, SetAllowsMultipleSelection, SetTreatsFilePackagesAsDirectories,
        TypeWithIdentifier, ArrayWithObject, SetAllowedContentTypes, FileUrlWithPath, SetDirectoryUrl, SetMessage, RunModal, Urls,
    };
}

/// <summary>Build Q: check before sending. <see cref="RespondsTo"/> works for instances and for classes alike:
/// object_getClass of a class object is its metaclass, which holds the class methods.</summary>
public static class ObjCGuard
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC)] private static extern IntPtr object_getClass(IntPtr obj);
    [DllImport(ObjC)] [return: MarshalAs(UnmanagedType.I1)] private static extern bool class_respondsToSelector(IntPtr cls, IntPtr sel);
    [DllImport(ObjC)] private static extern IntPtr sel_registerName(string name);
    [DllImport(ObjC)] private static extern IntPtr objc_getClass(string name);

    public static IntPtr Sel(string name) => sel_registerName(name);
    public static IntPtr Class(string name) => objc_getClass(name);

    /// <summary>True when <paramref name="receiver"/> (an object or a class) responds to <paramref name="selector"/>.
    /// Never throws; a null receiver or any runtime failure answers false.</summary>
    public static bool RespondsTo(IntPtr receiver, string selector)
    {
        if (receiver == IntPtr.Zero || !OperatingSystem.IsMacOS()) return false;
        try
        {
            var cls = object_getClass(receiver);
            if (cls == IntPtr.Zero) return false;
            var ok = class_respondsToSelector(cls, sel_registerName(selector));
            if (!ok) AppLog.Warn($"Objective-C receiver doesn't respond to '{selector}'; skipped.");
            return ok;
        }
        catch { return false; }
    }
}
