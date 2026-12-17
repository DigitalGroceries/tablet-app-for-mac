using System.Linq;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>V35 #342 (jhalmos, Reddit): a pen button's second action on a double press, kept in the driver's
/// BindingSettings.PenButtonDoublePress next to the pen buttons (same index). The pen button's own store is never touched,
/// so everything that reads a pen button works as before. Since #342b a radial-menu button may have one too (it then replaces
/// the colour-palette double press).</summary>
public static class PenDoublePress
{
    /// <summary>The second action of pen button <paramref name="index"/> (0-based); Unbound when Off.</summary>
    public static AuxBinding Read(BindingSettings b, int index)
    {
        var list = b.PenButtonDoublePress;
        if (list == null || index < 0 || index >= list.Count) return AuxBinding.Unbound;
        return AuxKeyBinding.ReadBinding(list[index]) ?? AuxBinding.Unbound;
    }

    /// <summary>V35 #342b: is the "Double press button" switch On (an action is set and enabled)?</summary>
    public static bool IsOn(BindingSettings b, int index)
    {
        var list = b.PenButtonDoublePress;
        return list != null && index >= 0 && index < list.Count && list[index]?.Path != null && list[index]!.Enable;
    }

    /// <summary>V35 #342b: set the action and the switch (Off keeps the action for later).</summary>
    public static void Write(BindingSettings b, int index, AuxBinding? second, bool on)
    {
        if (index < 0 || index >= b.PenButtons.Count) return;
        var store = second is { IsBound: true } ? AuxKeyBinding.MakeBinding(second) : null;
        if (store != null) store.Enable = on;
        b.PenButtonDoublePress = PenLongPress.Put(b.PenButtonDoublePress, b.PenButtons.Count, index, store);
    }

    /// <summary>V35 #342b: turn the switch On or Off and keep the action. False when there is no action to turn On.</summary>
    public static bool SetOn(BindingSettings b, int index, bool on)
    {
        var action = Read(b, index);
        if (!action.IsBound) return false;
        Write(b, index, action, on);
        return true;
    }

    /// <summary>Set (or with Unbound/null, turn Off) the second action of pen button <paramref name="index"/>. When no pen
    /// button has one left, the list goes back to null, so the settings file is as it was before.</summary>
    public static void Write(BindingSettings b, int index, AuxBinding? second)
    {
        if (index < 0 || index >= b.PenButtons.Count) return;
        var store = second is { IsBound: true } ? AuxKeyBinding.MakeBinding(second) : null;
        var list = b.PenButtonDoublePress?.ToList() ?? new System.Collections.Generic.List<PluginSettingStore?>();
        while (list.Count < b.PenButtons.Count) list.Add(null);
        list[index] = store;
        b.PenButtonDoublePress = list.Any(s => s?.Path != null) ? new PluginSettingStoreCollection(list!) : null;
    }

    /// <summary>V35 #342b (decided with Grok Bot, 17 Dec 2026): every pen button offers a double press; on a radial-menu button
    /// it replaces the menu's own colour-palette double press while the switch is On.</summary>
    public static bool Offered(PluginSettingStore? penButton) => true;
}
