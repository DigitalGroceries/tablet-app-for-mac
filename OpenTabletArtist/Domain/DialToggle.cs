using System.Collections.Generic;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>
/// V33 #267 step 5 (Digital Groceries, 2 Dec 2026: the dials "do exactly what the touch ring is doing"; Wacom User Help PTK670: "Use 'Dial toggle'
/// to switch between Modes by pressing the center ExpressKey located in the set of ExpressKeys closest to the Dial"). A dial has no centre button
/// (its driver file gives it none), so the centre key of the key ring next to it stands in for one: the ring-mode code reads and writes a VIEW of
/// the dial whose one button slot IS that ExpressKey. So a dial gets the Touch Ring's four modes, Next mode, Do nothing or a shortcut, with the
/// ring's own tested logic, and only the reading and writing of the wheel know about dials. A key with nothing on it becomes the Dial toggle when
/// the dial is first shown (the ring's unset-ring rule), like Wacom's default; a key the user set to something else keeps it, and the dial then
/// uses mode 1, as a ring does whose centre button doesn't switch modes.
/// The 2025 Intuos Pro's keys come five to a ring, the centre key last (OpenTabletDriver IntuosV3AuxReport: keys 1-4 from one byte, key 5 a lone
/// bit of a second byte, then 6-9 and 10), so dial N's toggle is key 5 x N (index 5N + 4). UNPROVEN on the tablet itself: the ExpressKeys page
/// lights the key pressed, so a user can tell us.
/// </summary>
public static class DialToggle
{
    public const int KeysPerRing = 5;

    /// <summary>The ExpressKey index (0-based) that toggles dial <paramref name="wheelIndex"/>, or null when the tablet has no such key.</summary>
    public static int? KeyFor(int wheelIndex, int auxButtonCount)
    {
        int key = wheelIndex * KeysPerRing + KeysPerRing - 1;
        return wheelIndex >= 0 && key < auxButtonCount ? key : null;
    }

    /// <summary>The dial as the ring-mode code sees it: its turns, thresholds and step, and one button slot holding ExpressKey <paramref name="key"/>.
    /// The turn stores are shared, not copied.</summary>
    public static WheelBindingSettings View(BindingSettings b, int wheelIndex, int key)
    {
        var w = b.WheelBindings[wheelIndex];
        return new WheelBindingSettings
        {
            ClockwiseRotation = w.ClockwiseRotation,
            CounterClockwiseRotation = w.CounterClockwiseRotation,
            ClockwiseActivationThreshold = w.ClockwiseActivationThreshold,
            CounterClockwiseActivationThreshold = w.CounterClockwiseActivationThreshold,
            StepSize = w.StepSize,
            // V33 #273: a strip with no toggle key yet is read with an empty slot (key -1): its modes stay on mode 1.
            WheelButtons = new PluginSettingStoreCollection(new[] { key >= 0 && key < b.AuxButtons.Count ? b.AuxButtons[key] : null! }),
        };
    }

    /// <summary>Write what the ring-mode code put into <paramref name="view"/> back into the dial and its toggle key; a Next on the key gets the
    /// dial's number, so it steps this dial only.</summary>
    public static void WriteBack(BindingSettings b, int wheelIndex, int key, WheelBindingSettings view)
    {
        var w = b.WheelBindings[wheelIndex];
        w.ClockwiseRotation = view.ClockwiseRotation;
        w.CounterClockwiseRotation = view.CounterClockwiseRotation;
        if (key < 0 || key >= b.AuxButtons.Count) return;   // V33 #273: a strip with no toggle key: nothing to write
        var toggle = view.WheelButtons.Count > 0 ? view.WheelButtons[0] : null;
        if (toggle?.Path == RingModeBinding.NextTypeName)
            toggle[RingModeBinding.WheelProperty] = new PluginSetting(RingModeBinding.WheelProperty, wheelIndex);
        b.AuxButtons[key] = toggle!;
    }

    /// <summary>V33 #273: the ExpressKey (0-based) that toggles wheel <paramref name="wheelIndex"/>'s modes, found by its binding (a Next for that
    /// wheel), or null. A Touch Strip's key is chosen by the user, so it is read from the key, not from a fixed place.</summary>
    public static int? FindKey(BindingSettings b, int wheelIndex)
    {
        for (int i = 0; i < b.AuxButtons.Count; i++)
            if (b.AuxButtons[i] is { Path: RingModeBinding.NextTypeName } s && RingModeBinding.WheelOf(s) == wheelIndex) return i;
        return null;
    }

    /// <summary>V33 #273 (Digital Groceries, 2 Dec 2026: "touch rings, dials or strips, they should all use the same style menu and functions"):
    /// make ExpressKey <paramref name="key"/> (null: none) the one that toggles strip <paramref name="wheelIndex"/>'s modes. The key's old binding
    /// is replaced; a key that toggled this strip before is cleared. With no key the strip uses mode 1.</summary>
    public static bool SetKey(BindingSettings b, int wheelIndex, int? key, IEnumerable<RingMode> modes)
    {
        if (wheelIndex < 0 || wheelIndex >= b.WheelBindings.Count) return false;
        if (FindKey(b, wheelIndex) is int old) b.AuxButtons[old] = null!;
        return key is int k && k >= 0 && k < b.AuxButtons.Count
            ? ApplyLayout(b, wheelIndex, k, modes, RingCentre.Next)
            : ApplyLayout(b, wheelIndex, -1, modes, RingCentre.Nothing);
    }

    /// <summary><see cref="RingModeBinding.ApplyLayout"/> for a dial (with <paramref name="key"/>) or a ring / strip (key null).</summary>
    public static bool ApplyLayout(BindingSettings b, int wheelIndex, int? key, IEnumerable<RingMode> modes, RingCentre centre)
    {
        if (wheelIndex < 0 || wheelIndex >= b.WheelBindings.Count) return false;
        if (key is not int k) return RingModeBinding.ApplyLayout(b.WheelBindings[wheelIndex], modes, centre);
        var view = View(b, wheelIndex, k);
        bool written = RingModeBinding.ApplyLayout(view, modes, centre);
        WriteBack(b, wheelIndex, k, view);
        return written;
    }
}
