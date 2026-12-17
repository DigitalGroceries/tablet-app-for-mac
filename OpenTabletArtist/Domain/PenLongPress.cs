using System.Collections.Generic;
using System.Linq;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>
/// V35 #342b (Digital Groceries' own mockup, 17 Dec 2026): a pen button's second action on a long press, kept in the driver's
/// BindingSettings.PenButtonLongPress next to the pen buttons (same index). The "Long press button" Off/On switch is the store's
/// Enable flag, so turning it Off keeps the chosen action for when it is turned On again.
/// <para/>An older "Right click; hold for the keyboard" button (<see cref="HoldKeyboardBinding"/>, V29 #160) reads as its click
/// (normal action) with Long press On = the on-screen keyboard; <see cref="Normalize"/> writes it that way before any change.
/// </summary>
public static class PenLongPress
{
    /// <summary>The long-press action of pen button <paramref name="index"/> (0-based) and whether its switch is On.</summary>
    public static (AuxBinding Action, bool On) Read(BindingSettings b, int index)
    {
        if (index < 0) return (AuxBinding.Unbound, false);
        var list = b.PenButtonLongPress;
        if (list != null && index < list.Count && list[index]?.Path != null)
            return (AuxKeyBinding.ReadBinding(list[index]) ?? AuxBinding.Unbound, list[index]!.Enable);
        if (index < b.PenButtons.Count && HoldKeyboardBinding.Is(b.PenButtons[index]))
            return (AuxBinding.OnScreenKeyboard, true);
        return (AuxBinding.Unbound, false);
    }

    /// <summary>Set pen button <paramref name="index"/>'s long-press action (null or Unbound: none) and its switch.</summary>
    public static void Write(BindingSettings b, int index, AuxBinding? action, bool on)
    {
        if (index < 0 || index >= b.PenButtons.Count) return;
        Normalize(b, index);
        var store = action is { IsBound: true } ? AuxKeyBinding.MakeBinding(action) : null;
        if (store != null) store.Enable = on;
        b.PenButtonLongPress = Put(b.PenButtonLongPress, b.PenButtons.Count, index, store);
    }

    /// <summary>Turn the switch On or Off and keep the action. Returns false when there is no action to turn On.</summary>
    public static bool SetOn(BindingSettings b, int index, bool on)
    {
        var (action, _) = Read(b, index);
        if (!action.IsBound) return false;
        Write(b, index, action, on);
        return true;
    }

    /// <summary>An older "click, hold for the keyboard" button becomes its click plus Long press On = on-screen keyboard (same
    /// behaviour), so the normal action and the long press can be changed one at a time.</summary>
    public static void Normalize(BindingSettings b, int index)
    {
        if (index < 0 || index >= b.PenButtons.Count || !HoldKeyboardBinding.Is(b.PenButtons[index])) return;
        var click = HoldKeyboardBinding.ReadButton(b.PenButtons[index]);
        b.PenButtons[index] = AuxKeyBinding.MakeMouseBinding(click);
        var list = b.PenButtonLongPress;
        bool hasOwn = list != null && index < list.Count && list[index]?.Path != null;
        if (!hasOwn)
            b.PenButtonLongPress = Put(list, b.PenButtons.Count, index, OnScreenKeyboardBinding.Make());
    }

    internal static PluginSettingStoreCollection? Put(PluginSettingStoreCollection? list, int count, int index, PluginSettingStore? store)
    {
        var l = list?.ToList() ?? new List<PluginSettingStore?>();
        while (l.Count < count) l.Add(null);
        l[index] = store;
        return l.Any(s => s?.Path != null) ? new PluginSettingStoreCollection(l!) : null;
    }
}
