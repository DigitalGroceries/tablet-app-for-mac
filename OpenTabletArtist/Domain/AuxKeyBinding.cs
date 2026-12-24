using OpenTabletArtist.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Newtonsoft.Json;
using OpenTabletDriver.Desktop.Binding;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>A keyboard key offered in the express-key picker, with a friendly label.</summary>
public sealed record KeyOption(string Display, string Value);

/// <summary>A keystroke an express key can send: optional Ctrl/Shift/Alt (and, on macOS, Cmd) modifiers
/// plus one key. No modifiers maps to a plain Key Binding; with modifiers, a Multi-Key Binding.
/// <para><see cref="Cmd"/> is OTD's <c>Application</c> key, which the macOS daemon sends as the Command key
/// (<c>MacOSVirtualKeyboard</c>: Application → kVK_Command with the Command flag), so Cmd+Z is
/// <c>Application+Z</c>. Optional and last so every existing Ctrl/Shift/Alt call site is unchanged.</para></summary>
public sealed record AuxCombo(bool Ctrl, bool Shift, bool Alt, string Key, bool Cmd = false)
{
    public static readonly AuxCombo Unbound = new(false, false, false, AuxKeyBinding.None);
    public bool IsBound => !string.IsNullOrEmpty(Key) && Key != AuxKeyBinding.None;
}

/// <summary>The kind of action an express key performs. <see cref="None"/> is an explicit "do
/// nothing" so an intentionally-unbound button reads clearly in the UI.</summary>
public enum AuxKind { None, Keyboard, Mouse, Scroll, RadialMenu, TouchToggle, DialToggle, OpenApp, OnScreenKeyboard, ColourPalette }

/// <summary>A full express-key binding the editor can model: nothing, a keyboard <see cref="AuxCombo"/>,
/// a mouse button, or a scroll direction. Carries each value so the UI keeps every editor's state
/// while switching type.</summary>
public sealed record AuxBinding(AuxKind Kind, AuxCombo Combo, string MouseButton, string Scroll, int? GestureSpeed = null,
    string? Menu = null, bool GestureInvert = false, int Dial = 0, bool Strip = false, int Parts = 0, string? App = null,
    float? PrecisionFactor = null, bool PrecisionToggle = false)
{
    public static readonly AuxBinding Unbound =
        new(AuxKind.None, AuxCombo.Unbound, AuxKeyBinding.None, AuxKeyBinding.None);

    public bool IsBound => Kind switch
    {
        AuxKind.Keyboard => Combo.IsBound,
        AuxKind.Mouse => IsSet(MouseButton),
        AuxKind.Scroll => IsSet(Scroll),
        AuxKind.RadialMenu => true,   // a radial menu with no slices set still opens (and closes on a tap)
        AuxKind.ColourPalette => true,
        AuxKind.TouchToggle => true,
        AuxKind.DialToggle => true,
        AuxKind.OpenApp => !string.IsNullOrWhiteSpace(App),
        AuxKind.OnScreenKeyboard => true,
        _ => false,
    };

    /// <summary>V28 #77: "Touch on/off" (finger touch on or off with each press).</summary>
    public static readonly AuxBinding TouchToggle =
        new(AuxKind.TouchToggle, AuxCombo.Unbound, AuxKeyBinding.None, AuxKeyBinding.None);

    /// <summary>V33 #267 step 5: "Dial toggle" (Wacom's name): the key steps dial <paramref name="dial"/>'s (0-based) four modes. Only
    /// offered on that dial's own key (<see cref="DialToggle.KeyFor"/>); the page writes it through the dial's modes.</summary>
    public static AuxBinding DialToggle(int dial) =>
        new(AuxKind.DialToggle, AuxCombo.Unbound, AuxKeyBinding.None, AuxKeyBinding.None, Dial: dial);

    /// <summary>V33 #273: Wacom's "Touch Strip Toggle" for strip <paramref name="strip"/> (0-based) of a tablet with <paramref name="strips"/>
    /// strips: the same binding as a dial's toggle, named for the strip.</summary>
    public static AuxBinding StripToggle(int strip, int strips) =>
        new(AuxKind.DialToggle, AuxCombo.Unbound, AuxKeyBinding.None, AuxKeyBinding.None, Dial: strip, Strip: true, Parts: strips);

    /// <summary>V35 #342b: shows or hides the floating on-screen keyboard.</summary>
    public static readonly AuxBinding OnScreenKeyboard =
        new(AuxKind.OnScreenKeyboard, AuxCombo.Unbound, AuxKeyBinding.None, AuxKeyBinding.None);

    /// <summary>V35 #343: a key or pen button that opens <paramref name="app"/> (an app path or bundle id).</summary>
    public static AuxBinding OpenApp(string? app) =>
        new(AuxKind.OpenApp, AuxCombo.Unbound, AuxKeyBinding.None, AuxKeyBinding.None, App: app);

    /// <summary>TASKS #42: a radial-menu binding holding <paramref name="menuJson"/> (null = the default menu).</summary>
    /// <summary>V36 item 63 (the owner 24 Dec 2026: "Add it so the user can assign a button to open either of them"): a button that opens
    /// the colour palette alone (the radial-menu binding with NoMenu, as pen buttons already had). The menu JSON carries the colours.</summary>
    public static AuxBinding ColourPalette(string? menuJson) => RadialMenu(menuJson) with { Kind = AuxKind.ColourPalette };

    public static AuxBinding RadialMenu(string? menuJson) =>
        new(AuxKind.RadialMenu, AuxCombo.Unbound, AuxKeyBinding.None, AuxKeyBinding.None, null,
            RadialMenuJson.Serialize(string.IsNullOrWhiteSpace(menuJson)
                ? RadialMenuDefaults.Create(Localizer.Te) : RadialMenuJson.Parse(menuJson)));

    private static bool IsSet(string v) => !string.IsNullOrEmpty(v) && v != AuxKeyBinding.None;
}

/// <summary>
/// Reads/writes a single-key "Key Binding" (OTD's <c>KeyBinding</c>) on a tablet's auxiliary buttons.
/// The simplest mapping: an express key sends one keyboard key. An unbound button is a <c>null</c>
/// entry in the profile's AuxButtons collection (matching how OTD stores "no binding").
/// </summary>
public static class AuxKeyBinding
{
    public const string KeyBindingPath = "OpenTabletDriver.Desktop.Binding.KeyBinding";
    public const string MultiKeyBindingPath = "OpenTabletDriver.Desktop.Binding.MultiKeyBinding";
    public const string MouseBindingPath = "OpenTabletDriver.Desktop.Binding.MouseBinding";
    public const string DoubleClickBindingPath = "OpenTabletDriver.Desktop.Binding.DoubleClickBinding";
    public const string MouseScrollBindingPath = "OpenTabletDriver.Desktop.Binding.MouseScrollBinding";

    /// <summary>Picker value for the Double Click pen-button / ExpressKey action.</summary>
    public const string DoubleClickValue = "DoubleClick";

    // One wheel tick (Windows/Linux). Negative scrolls up/left, positive down/right.
    private const int ScrollTick = 120;
    private const string Up = "Up", Down = "Down", Left = "Left", Right = "Right";

    /// <summary>Picker sentinel + OTD's own key name for "no key": maps to an unbound button.</summary>
    public const string None = "None";

    // Modifier key names OTD accepts; we recognize the Left/Right variants when reading but always
    // write the side-agnostic canonical form.
    private static readonly string[] CtrlNames = { "Control", "LeftControl", "RightControl" };
    private static readonly string[] ShiftNames = { "Shift", "LeftShift", "RightShift" };
    private static readonly string[] AltNames = { "Alt", "LeftAlt", "RightAlt" };
    // OTD's name for the Command key on macOS (the Menu/Application key elsewhere).
    private const string CmdKey = "Application";
    private static readonly string[] CmdNames = { "Application", "LeftApplication", "RightApplication" };

    /// <summary>The assigned key for an aux store, or <see cref="None"/> when unbound or the store is
    /// some other (non single-key) binding.</summary>
    public static string ReadKey(PluginSettingStore? store)
    {
        if (store?.Path != KeyBindingPath) return None;
        var key = store.Settings?.FirstOrDefault(s => s.Property == "Key")?.Value?.ToString();
        return string.IsNullOrEmpty(key) ? None : key;
    }

    /// <summary>A <c>KeyBinding</c> store for <paramref name="key"/>, or null (unbound) for
    /// <see cref="None"/>/empty. Built by path since the app doesn't reference the binding type.</summary>
    public static PluginSettingStore? MakeKeyBinding(string? key)
    {
        if (string.IsNullOrEmpty(key) || key == None) return null;
        var store = NewStore(KeyBindingPath);
        store.Settings.Add(new PluginSetting("Key", key));
        return store;
    }

    /// <summary>Parse an aux store into a (modifiers + key) combo. Returns null when the binding is
    /// something this editor doesn't model — a different binding type, or a multi-key macro that
    /// isn't "modifiers + one key" — so the UI can flag it instead of misrepresenting it.</summary>
    public static AuxCombo? ReadCombo(PluginSettingStore? store)
    {
        if (store?.Path == null) return AuxCombo.Unbound; // unbound button
        if (store.Path == KeyBindingPath)
            return new AuxCombo(false, false, false, ReadKey(store));
        if (store.Path == MultiKeyBindingPath)
        {
            var keysStr = store.Settings?.FirstOrDefault(s => s.Property == "Keys")?.Value?.ToString();
            if (string.IsNullOrEmpty(keysStr)) return AuxCombo.Unbound;
            return ParseKeys(keysStr);
        }
        return null; // some other binding type (mouse, scroll, …)
    }

    /// <summary>Parse an OTD multi-key string ("Application+Shift+Z") into a (modifiers + key) combo, or
    /// null when it isn't "modifiers + one key". Empty/null = <see cref="AuxCombo.Unbound"/>.</summary>
    public static AuxCombo? ParseKeys(string? keysStr)
    {
        if (string.IsNullOrWhiteSpace(keysStr)) return AuxCombo.Unbound;
        bool ctrl = false, shift = false, alt = false;
        var segs = keysStr.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        // Application is a held modifier (Cmd) only when another key follows it in the chord; on its
        // own it stays the main key, so an existing "Control+Application" (Menu) binding reads as before.
        bool cmd = segs.Any(s => !CtrlNames.Contains(s) && !ShiftNames.Contains(s) && !AltNames.Contains(s)
                                 && !CmdNames.Contains(s))
                   && segs.Any(s => CmdNames.Contains(s));
        string? mainKey = null;
        foreach (var seg in segs)
        {
            if (CtrlNames.Contains(seg)) ctrl = true;
            else if (ShiftNames.Contains(seg)) shift = true;
            else if (AltNames.Contains(seg)) alt = true;
            else if (cmd && CmdNames.Contains(seg)) { /* the Cmd modifier, already counted */ }
            else if (mainKey == null) mainKey = seg;
            else return null; // more than one non-modifier key — beyond our simple model
        }
        return mainKey == null ? null : new AuxCombo(ctrl, shift, alt, mainKey, cmd);
    }

    /// <summary>The OTD multi-key string for a combo ("Application+Shift+Z"; Cmd first), or "" when
    /// unbound.</summary>
    public static string FormatKeys(AuxCombo combo)
    {
        if (!combo.IsBound) return "";
        var parts = new List<string>();
        if (combo.Cmd) parts.Add(CmdKey);   // Cmd first: "Application+Shift+Z" is the order proven on a Mac
        if (combo.Ctrl) parts.Add("Control");
        if (combo.Shift) parts.Add("Shift");
        if (combo.Alt) parts.Add("Alt");
        parts.Add(combo.Key);
        return string.Join("+", parts);
    }

    /// <summary>Build the right store for a combo: a Key Binding when there are no modifiers, a
    /// Multi-Key Binding when there are, or null (unbound) when there's no key.</summary>
    public static PluginSettingStore? MakeBinding(AuxCombo combo)
    {
        if (!combo.IsBound) return null;
        if (!combo.Ctrl && !combo.Shift && !combo.Alt && !combo.Cmd) return MakeKeyBinding(combo.Key);

        var store = NewStore(MultiKeyBindingPath);
        store.Settings.Add(new PluginSetting("Keys", FormatKeys(combo)));
        return store;
    }

    /// <summary>The mouse button assigned to an aux store, or "None" when unbound / not a mouse binding.</summary>
    public static string ReadMouseButton(PluginSettingStore? store)
    {
        if (store?.Path == DoubleClickBindingPath) return DoubleClickValue;
        if (store?.Path != MouseBindingPath) return None;
        var b = store.Settings?.FirstOrDefault(s => s.Property == "Button")?.Value?.ToString();
        return string.IsNullOrEmpty(b) ? None : b;
    }

    /// <summary>A Mouse Button Binding store, or null (unbound) for "None"/empty.</summary>
    public static PluginSettingStore? MakeMouseBinding(string? button)
    {
        if (string.IsNullOrEmpty(button) || button == None) return null;
        if (button == DoubleClickValue)
            return NewStore(DoubleClickBindingPath);
        var store = NewStore(MouseBindingPath);
        store.Settings.Add(new PluginSetting("Button", button));
        return store;
    }

    /// <summary>The scroll direction (Up/Down/Left/Right) for an aux store, or "None" when unbound /
    /// not a scroll binding.</summary>
    public static string ReadScroll(PluginSettingStore? store)
    {
        if (PrecisionModeBinding.Is(store)) return PrecisionModeBinding.Value;     // V36 item 23
        if (PenScrollBinding.IsSwipe(store)) return PenScrollBinding.SwipeValue;   // V36 item 45
        if (PenScrollBinding.Is(store)) return PenScrollBinding.ScrollValue;
        if (PenZoomBinding.Is(store))
            return PenZoomBinding.ReadMode(store) == PenZoomBinding.ModePanZoom
                ? PenZoomBinding.PanZoomValue : PenZoomBinding.ZoomValue;
        if (store?.Path != MouseScrollBindingPath) return None;
        var direction = store.Settings?.FirstOrDefault(s => s.Property == "Direction")?.Value?.ToString();
        var amount = store.Settings?.FirstOrDefault(s => s.Property == "Amount") is { HasValue: true } s
            ? s.GetValue<int>() : ScrollTick;
        var horizontal = string.Equals(direction, "Horizontal", StringComparison.OrdinalIgnoreCase);
        return horizontal ? (amount < 0 ? Left : Right) : (amount < 0 ? Up : Down);
    }

    /// <summary>A Mouse Scroll Binding store for a direction, or null (unbound) for "None".</summary>
    public static PluginSettingStore? MakeScrollBinding(string? scroll, int? gestureSpeed = null, bool gestureInvert = false,
        float? precisionFactor = null, bool precisionToggle = false)
    {
        if (string.IsNullOrEmpty(scroll) || scroll == None) return null;
        if (scroll == PrecisionModeBinding.Value)   // V36 item 23
            return PrecisionModeBinding.Make(precisionFactor ?? PrecisionMath.DefaultFactor, precisionToggle);
        var speed = gestureSpeed ?? PenScrollMath.DefaultSpeed;
        if (scroll == PenScrollBinding.SwipeValue) return PenScrollBinding.Make(axes: PenScrollAxes.Swipe);   // V36 item 45
        if (scroll == PenScrollBinding.ScrollValue) return PenScrollBinding.Make(speed, invert: gestureInvert);
        if (scroll == PenZoomBinding.ZoomValue) return PenZoomBinding.MakeZoom(speed);
        if (scroll == PenZoomBinding.PanZoomValue) return PenZoomBinding.MakePanZoom(speed);
        var horizontal = scroll is Left or Right;
        var amount = scroll is Up or Left ? -ScrollTick : ScrollTick;
        var store = NewStore(MouseScrollBindingPath);
        store.Settings.Add(new PluginSetting("Direction", horizontal ? "Horizontal" : "Vertical"));
        store.Settings.Add(new PluginSetting("Amount", amount));
        store.Settings.Add(new PluginSetting("Interval", 300)); // OTD's default auto-repeat interval
        return store;
    }

    /// <summary>Parse any aux store into the editor's unified model, or null when it's a binding the
    /// editor can't represent (adaptive, Windows Ink, or a multi-key macro). An unbound or
    /// value-less store reads as <see cref="AuxBinding.Unbound"/> (the explicit None type).</summary>
    public static AuxBinding? ReadBinding(PluginSettingStore? store)
    {
        if (store?.Path == null) return AuxBinding.Unbound;
        if (RadialMenuBinding.IsPaletteOnly(store)) return AuxBinding.ColourPalette(RadialMenuBinding.ReadMenuJson(store));   // V36 item 63
        if (RadialMenuBinding.Is(store)) return AuxBinding.RadialMenu(RadialMenuBinding.ReadMenuJson(store));
        if (TouchToggleBinding.Is(store)) return AuxBinding.TouchToggle;
        if (OpenAppBinding.Is(store)) return AuxBinding.OpenApp(OpenAppBinding.ReadApp(store));
        if (OnScreenKeyboardBinding.Is(store)) return AuxBinding.OnScreenKeyboard;
        if (store.Path == MouseBindingPath || store.Path == DoubleClickBindingPath)
        {
            var button = ReadMouseButton(store);
            return button == None ? AuxBinding.Unbound
                : new AuxBinding(AuxKind.Mouse, AuxCombo.Unbound, button, None);
        }
        if (PrecisionModeBinding.Is(store))   // V36 item 23
            return new AuxBinding(AuxKind.Scroll, AuxCombo.Unbound, None, PrecisionModeBinding.Value,
                PrecisionFactor: PrecisionModeBinding.ReadFactor(store), PrecisionToggle: PrecisionModeBinding.ReadToggle(store));
        if (store.Path == MouseScrollBindingPath || PenScrollBinding.Is(store) || PenZoomBinding.Is(store))
        {
            int? speed = PenScrollBinding.Is(store) ? PenScrollBinding.ReadSpeed(store)
                : PenZoomBinding.Is(store) ? PenZoomBinding.ReadSpeed(store) : null;
            return new AuxBinding(AuxKind.Scroll, AuxCombo.Unbound, None, ReadScroll(store), speed,
                GestureInvert: PenScrollBinding.Is(store) && PenScrollBinding.ReadInvert(store));
        }
        var combo = ReadCombo(store);
        if (combo == null) return null;                       // a binding the editor can't model
        return combo.IsBound ? new AuxBinding(AuxKind.Keyboard, combo, None, None) : AuxBinding.Unbound;
    }

    /// <summary>Build the store for a unified binding (keyboard / mouse button / scroll), or null
    /// (unbound) for the None type.</summary>
    public static PluginSettingStore? MakeBinding(AuxBinding binding) => binding.Kind switch
    {
        AuxKind.Keyboard => MakeBinding(binding.Combo),
        AuxKind.Mouse => MakeMouseBinding(binding.MouseButton),
        AuxKind.Scroll => MakeScrollBinding(binding.Scroll, binding.GestureSpeed, binding.GestureInvert, binding.PrecisionFactor, binding.PrecisionToggle),
        AuxKind.RadialMenu => RadialMenuBinding.Make(binding.Menu),
        AuxKind.ColourPalette => RadialMenuBinding.PaletteOnly(binding.Menu),
        AuxKind.TouchToggle => TouchToggleBinding.Make(),
        AuxKind.OpenApp => string.IsNullOrWhiteSpace(binding.App) ? null : OpenAppBinding.Make(binding.App),
        AuxKind.OnScreenKeyboard => OnScreenKeyboardBinding.Make(),
        AuxKind.DialToggle => RingModeBinding.MakeDialToggle(binding.Dial),   // the page normally writes it with the dial's modes
        _ => null,
    };

    /// <summary>Human-readable summary of a binding for the read-only card: "Ctrl + Z", "Left click",
    /// "Scroll up", or "Do nothing" when the button/wheel isn't bound to anything.</summary>
    public static string Describe(AuxBinding binding) => binding.Kind switch
    {
        AuxKind.Keyboard => binding.Combo.IsBound ? DescribeCombo(binding.Combo) : "Do nothing",
        AuxKind.Mouse => IsBoundValue(binding.MouseButton) ? DescribeMouse(binding.MouseButton) : "Do nothing",
        AuxKind.Scroll => DescribeScroll(binding.Scroll),
        AuxKind.RadialMenu => RadialMenuBinding.Describe(RadialMenuJson.Parse(binding.Menu), Localizer.Te),
        AuxKind.ColourPalette => Localizer.Te("palette_spot.switch", "Colour palette"),
        AuxKind.TouchToggle => TouchToggleBinding.Describe(),
        AuxKind.OpenApp => OpenAppBinding.Describe(binding.App),
        AuxKind.OnScreenKeyboard => OnScreenKeyboardBinding.Describe(),
        AuxKind.DialToggle => binding.Strip ? DescribeStripToggle(binding.Dial, binding.Parts) : DescribeDialToggle(binding.Dial),
        _ => "Do nothing",
    };

    /// <summary>V33 #267 step 5: "Dial 1 toggle".</summary>
    public static string DescribeDialToggle(int dial) =>
        Localizer.Te("binding.dial.toggle", "Dial {number} toggle").Replace("{number}", (dial + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>V33 #273: "Touch Strip toggle", or "Left Touch Strip toggle" / "Right Touch Strip toggle" with two strips.</summary>
    public static string DescribeStripToggle(int strip, int strips) =>
        strips <= 1 ? Localizer.Te("binding.strip.toggle", "Touch Strip toggle")
        : strip == 0 ? Localizer.Te("binding.strip.toggle_left", "Left Touch Strip toggle")
        : Localizer.Te("binding.strip.toggle_right", "Right Touch Strip toggle");

    private static string DescribeScroll(string scroll) => scroll switch
    {
        _ when scroll == PrecisionModeBinding.Value =>   // V36 item 23
            Localizer.Te("binding.scroll.precision", "Precision mode (finer pointer)"),
        _ when scroll == PenScrollBinding.SwipeValue =>
            Localizer.Te("binding.scroll.pen_swipe", "Move pen to go back / forward"),
        _ when scroll == PenScrollBinding.ScrollValue =>
            Localizer.Te("binding.scroll.pen", "Move pen to scroll"),
        _ when scroll == PenZoomBinding.ZoomValue =>
            Localizer.Te("binding.scroll.pen_zoom", "Move pen to zoom"),
        _ when scroll == PenZoomBinding.PanZoomValue =>
            Localizer.Te("binding.scroll.pen_pan_zoom", "Move pen to pan and zoom"),
        _ when IsBoundValue(scroll) => $"Scroll {scroll.ToLowerInvariant()}",
        _ => "Do nothing",
    };

    private static bool IsBoundValue(string v) => !string.IsNullOrEmpty(v) && v != None;

    /// <summary>What the Cmd modifier is called on this platform: the Command key on macOS; OTD's
    /// Application key is the Menu key elsewhere.</summary>
    public static string CmdLabel => OperatingSystem.IsMacOS() ? "Cmd" : "Menu";

    /// <summary>What the Alt modifier is called on this platform (Option on a Mac keyboard).</summary>
    public static string AltLabel => OperatingSystem.IsMacOS() ? "Option" : "Alt";

    public static string DescribeCombo(AuxCombo c)
    {
        // macOS: Apple's own notation, modifiers in Apple's order (Control, Option, Shift, Command) then the
        // key, e.g. ⌘Z for Undo and ⇧⌘Z for Redo — what Mac menus show.
        if (OperatingSystem.IsMacOS())
            return (c.Ctrl ? "⌃" : "") + (c.Alt ? "⌥" : "") + (c.Shift ? "⇧" : "") + (c.Cmd ? "⌘" : "")
                   + KeyDisplay(c.Key);

        var parts = new List<string>();
        if (c.Cmd) parts.Add(CmdLabel);
        if (c.Ctrl) parts.Add("Ctrl");
        if (c.Shift) parts.Add("Shift");
        if (c.Alt) parts.Add(AltLabel);
        parts.Add(KeyDisplay(c.Key));
        return string.Join(" + ", parts);
    }

    /// <summary>The friendly display name for a stored key value (e.g. "D0" → "0"), from the picker list; a media key
    /// by its name in the app's language (V29 #150: the Touch Ring rows showed "BrightnessUp").</summary>
    private static string KeyDisplay(string value) =>
        MediaKeyName(value) ?? ModifierKeyName(value) ?? Options.FirstOrDefault(o => o.Value == value)?.Display
        ?? KeyDisplayName(value);

    /// <summary>TASKS #212 part 5: a modifier held on its own (Wacom's factory Shift / Ctrl/Cmd / Alt/Opt keys) by the
    /// name on this platform's keyboard, or null for any other key. OTD's "Application" key is Command on a Mac.</summary>
    public static string? ModifierKeyName(string? value) => value switch
    {
        "Application" => OperatingSystem.IsMacOS() ? Localizer.Te("keymap.fn.command", "Command") : "Menu",
        "Alt" => OperatingSystem.IsMacOS() ? Localizer.Te("keymap.fn.option", "Option") : "Alt",
        "Shift" => Localizer.Te("keymap.fn.shift", "Shift"),
        "Control" => "Control",
        _ => null,
    };

    /// <summary>The Media tab's keys by name, in the app's language, or null for any other key.</summary>
    public static string? MediaKeyName(string? value) => value switch
    {
        "Mute" => Localizer.Te("binding.media.mute", "Mute"),
        "VolumeDown" => Localizer.Te("binding.media.volume_down", "Volume down"),
        "VolumeUp" => Localizer.Te("binding.media.volume_up", "Volume up"),
        "PlayPause" => Localizer.Te("binding.media.play_pause", "Play / Pause"),
        "PreviousSong" => Localizer.Te("binding.media.previous", "Previous track"),
        "NextSong" => Localizer.Te("binding.media.next", "Next track"),
        "StopSong" => Localizer.Te("binding.media.play_pause", "Play / Pause"),   // V35: a Mac has no Stop; it sends Play/Pause
        "BrightnessDown" => Localizer.Te("binding.media.brightness_down", "Brightness down"),
        "BrightnessUp" => Localizer.Te("binding.media.brightness_up", "Brightness up"),
        _ => null,
    };

    private static string DescribeMouse(string button) => button switch
    {
        "Left" => Localizer.Te("binding.mouse.left", "Left click"),
        "Right" => Localizer.Te("binding.mouse.right", "Right click"),
        "Middle" => Localizer.Te("binding.mouse.middle", "Middle click"),
        "Backward" => Localizer.Te("binding.mouse.back", "Back button"),
        "Forward" => Localizer.Te("binding.mouse.forward", "Forward button"),
        DoubleClickValue => Localizer.Te("binding.mouse.double_click", "Double click"),
        _ => button,
    };

    /// <summary>Scroll directions offered in the picker. No "None" — unbinding is the None type.</summary>
    public static IReadOnlyList<KeyOption> ScrollOptions { get; } = new List<KeyOption>
    {
        new("Up", Up),
        new("Down", Down),
        new("Left", Left),
        new("Right", Right),
        new("Move pen to scroll", PenScrollBinding.ScrollValue),
        new("Move pen to zoom", PenZoomBinding.ZoomValue),
        new("Move pen to pan and zoom", PenZoomBinding.PanZoomValue),
    };

    /// <summary>True when the scroll picker value needs a Slow–Fast speed slider (pen gestures).</summary>
    public static bool IsPenGestureScroll(string? scroll) =>
        scroll == PenScrollBinding.ScrollValue
        || scroll == PenZoomBinding.ZoomValue
        || scroll == PenZoomBinding.PanZoomValue;

    /// <summary>Mouse buttons offered in the picker (OTD's MouseButton enum names; "Back" reads nicer
    /// than the stored "Backward"). No "None" — unbinding is the explicit None binding type.</summary>
    public static IReadOnlyList<KeyOption> MouseButtonOptions => new List<KeyOption>
    {
        new("Left", "Left"),
        new("Right", "Right"),
        new("Middle", "Middle"),
        new("Back", "Backward"),
        new("Forward", "Forward"),
        new(Localizer.Te("binding.mouse.double_click", "Double click"), DoubleClickValue),
    };

    internal static PluginSettingStore NewStore(string path)
    {
        var store = JsonConvert.DeserializeObject<PluginSettingStore>(
            $$"""{"Path":"{{path}}","Enable":true,"Settings":[]}""")!;
        store.Settings ??= new ObservableCollection<PluginSetting>();
        return store;
    }

    /// <summary>Every key the daemon accepts on this platform, straight from OTD's own validated key
    /// set (Windows → the virtual-keyboard key map), so the picker never drifts from what actually
    /// works. Digits show as "0".."9" but store as OTD's "D0".."D9"; other keys keep OTD's name.
    /// Falls back to a curated subset if OTD's list is unavailable (tests / non-desktop).</summary>
    public static IReadOnlyList<KeyOption> Options { get; } = BuildOptions();

    /// <summary>V33 #287: a key name this platform's keyboard can press (the action lists use these names).</summary>
    public static bool IsKnownKey(string? key) => !string.IsNullOrEmpty(key) && Options.Any(o => o.Value == key);

    private static IReadOnlyList<KeyOption> BuildOptions()
    {
        try
        {
            var valid = KeyBinding.ValidKeys;
            if (valid != null)
            {
                var list = valid
                    .Where(k => !string.IsNullOrEmpty(k) && k != None)
                    .Select(k => new KeyOption(KeyDisplayName(k), k))
                    .ToList();
                if (list.Count > 0) return list;
            }
        }
        catch { /* OTD list unavailable — fall back to the curated subset below */ }
        return CuratedOptions();
    }

    /// <summary>Friendly label for a stored key name: bare digit for "D0".."D9", the printed sign for a punctuation key
    /// (#251 S6: the build 1 test showed "⌘Equal", "RightBracket", "Section", "Plus" and "ForwardSlash"), else OTD's own name.
    /// Only what people read changes; the stored value stays OTD's name.</summary>
    internal static string KeyDisplayName(string value) =>
        value.Length == 2 && value[0] == 'D' && char.IsDigit(value[1]) ? value[1].ToString()
        : KeypadName(value) ?? PunctuationSign(value) ?? value;

    /// <summary>V33 #287: number-pad keys by the name the DAW manuals use ("Num 0", "Num *"), so Cubase's Record shows as "Num *".</summary>
    internal static string? KeypadName(string value) => value switch
    {
        "Add" => "Num +", "Subtract" => "Num -", "Multiply" => "Num *", "Divide" => "Num /", "Decimal" => "Num .",
        _ when value.Length == 7 && value.StartsWith("Keypad", StringComparison.Ordinal) && char.IsDigit(value[6]) => "Num " + value[6],
        _ => null,
    };

    /// <summary>#251 S6: the sign printed on a punctuation key, by OTD's name for it, or null for any other key.
    /// A switch, not a table: <see cref="Options"/> is built while the class starts, before later fields are set.</summary>
    internal static string? PunctuationSign(string value) => value switch
    {
        "Equal" => "=", "Minus" => "-", "Plus" => "+",
        "LeftBracket" => "[", "RightBracket" => "]",
        "Section" => "§", "Grave" => "`",
        "ForwardSlash" or "Slash" => "/", "Backslash" => "\\",
        "Semicolon" => ";", "Quote" => "'", "Comma" => ",", "Period" => ".",
        // #251 S10: the keypad's Clear key by Apple's sign for it, so it is not a second "Clear" next to the
        // Change window's own Clear button (which removes the action).
        "Clear" => "⌧",
        _ => null,
    };

    private static IReadOnlyList<KeyOption> CuratedOptions()
    {
        var list = new List<KeyOption>();
        for (char c = 'A'; c <= 'Z'; c++) list.Add(new(c.ToString(), c.ToString()));
        for (int d = 0; d <= 9; d++) list.Add(new(d.ToString(), $"D{d}"));
        for (int f = 1; f <= 12; f++) list.Add(new($"F{f}", $"F{f}"));
        foreach (var k in new[] { "Space", "Enter", "Tab", "Escape", "Backspace", "Delete",
                                  "Insert", "Home", "End", "PageUp", "PageDown",
                                  "Up", "Down", "Left", "Right" })
            list.Add(new(k, k));
        return list;
    }
}
