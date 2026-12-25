using System.Linq;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>V36 item 79: read and write each pen button's triple-press action in
/// <see cref="BindingSettings.PenButtonTriplePress"/>, the same way <see cref="PenDoublePress"/> does for double press.</summary>
public static class PenTriplePress
{
    /// <summary>The triple-press action of pen button <paramref name="index"/> (0-based), or <see cref="AuxBinding.Unbound"/>.</summary>
    public static AuxBinding Read(BindingSettings b, int index)
    {
        var list = b.PenButtonTriplePress;
        if (list == null || index < 0 || index >= list.Count) return AuxBinding.Unbound;
        return AuxKeyBinding.ReadBinding(list[index]) ?? AuxBinding.Unbound;
    }

    /// <summary>Whether pen button <paramref name="index"/>'s triple press is On (has an action and is enabled).</summary>
    public static bool IsOn(BindingSettings b, int index)
    {
        var list = b.PenButtonTriplePress;
        return list != null && index >= 0 && index < list.Count && list[index]?.Path != null && list[index]!.Enable;
    }

    /// <summary>Set the action and On/Off state (Off keeps the action for later).</summary>
    public static void Write(BindingSettings b, int index, AuxBinding? third, bool on)
    {
        if (index < 0 || index >= b.PenButtons.Count) return;
        var store = third is { IsBound: true } ? AuxKeyBinding.MakeBinding(third) : null;
        if (store != null) store.Enable = on;
        b.PenButtonTriplePress = PenLongPress.Put(b.PenButtonTriplePress, b.PenButtons.Count, index, store);
    }

    /// <summary>Turn On or Off and keep the action. False when there is no action to turn On.</summary>
    public static bool SetOn(BindingSettings b, int index, bool on)
    {
        var action = Read(b, index);
        if (!action.IsBound) return false;
        Write(b, index, action, on);
        return true;
    }

    /// <summary>Set (or with Unbound/null, clear) the triple-press action of pen button <paramref name="index"/>.
    /// When no pen button has one left, the list goes back to null.</summary>
    public static void Write(BindingSettings b, int index, AuxBinding? third)
    {
        if (index < 0 || index >= b.PenButtons.Count) return;
        var store = third is { IsBound: true } ? AuxKeyBinding.MakeBinding(third) : null;
        var list = b.PenButtonTriplePress?.ToList() ?? new System.Collections.Generic.List<PluginSettingStore?>();
        while (list.Count < b.PenButtons.Count) list.Add(null);
        list[index] = store;
        b.PenButtonTriplePress = list.Any(s => s?.Path != null) ? new PluginSettingStoreCollection(list!) : null;
    }

    /// <summary>Every pen button offers a triple press.</summary>
    public static bool Offered(PluginSettingStore? penButton) => true;
}
