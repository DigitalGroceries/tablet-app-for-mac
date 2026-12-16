using System.Linq;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>V35 #342 (jhalmos, Reddit): a pen button's second action on a double press, kept in the driver's
/// BindingSettings.PenButtonDoublePress next to the pen buttons (same index). The pen button's own store is never touched,
/// so everything that reads a pen button works as before. The radial menu button has its own double press (the colour
/// palette), so it has none here.</summary>
public static class PenDoublePress
{
    /// <summary>The second action of pen button <paramref name="index"/> (0-based); Unbound when Off.</summary>
    public static AuxBinding Read(BindingSettings b, int index)
    {
        var list = b.PenButtonDoublePress;
        if (list == null || index < 0 || index >= list.Count) return AuxBinding.Unbound;
        return AuxKeyBinding.ReadBinding(list[index]) ?? AuxBinding.Unbound;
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

    /// <summary>The radial menu button keeps its own double press (the colour palette), so it offers none.</summary>
    public static bool Offered(PluginSettingStore? penButton) => !RadialMenuBinding.Is(penButton);
}
