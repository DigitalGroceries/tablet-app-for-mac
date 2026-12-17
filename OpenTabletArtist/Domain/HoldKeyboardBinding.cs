using System.Linq;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>
/// V29 #160 (Digital Groceries 20 Nov ~09:05-09:24): pen button 1 right-clicks on a quick press and shows or hides the floating keyboard when
/// held (~0.5 s). Factory setting for pen button 1. The other choice, "Right-click only" (named "Drag with the right button" in test build 7; Digital Groceries 20 Nov: "Very confusing name"), is the plain right click
/// (the button's Default), which can be held down to drag. Plugin type <c>OpenTabletArtist.Dynamics.HoldForKeyboardBinding</c>.
/// </summary>
public static class HoldKeyboardBinding
{
    public const string BindingTypeName = "OpenTabletArtist.Dynamics.HoldForKeyboardBinding";
    public const string ButtonProperty = "Button", HoldMsProperty = "HoldMs";
    public const int DefaultHoldMs = 500;

    public static bool Is(PluginSettingStore? store) => store?.Path == BindingTypeName;

    /// <summary>The click of a quick press ("Right" when not set).</summary>
    public static string ReadButton(PluginSettingStore? store)
    {
        var v = store?.Settings?.FirstOrDefault(s => s.Property == ButtonProperty)?.GetValue<string>();
        return string.IsNullOrWhiteSpace(v) ? "Right" : v;
    }

    public static PluginSettingStore Make(string button = "Right", int holdMs = DefaultHoldMs)
    {
        var store = AuxKeyBinding.NewStore(BindingTypeName);
        store.Settings.Add(new PluginSetting(ButtonProperty, button));
        store.Settings.Add(new PluginSetting(HoldMsProperty, holdMs));
        return store;
    }
}
