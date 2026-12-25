using System;
using System.Collections.Generic;
using System.Linq;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>
/// App side of pen scroll (hold a pen button or ExpressKey and move the pen to scroll; plugin types
/// <c>OpenTabletArtist.Dynamics.PenScrollBinding</c> and <c>PenScrollFilter</c>). Builds and reads the
/// binding store by path, as the app doesn't reference the plugin, and keeps the filter in the profile
/// exactly while a pen scroll binding exists.
/// </summary>
public static class PenScrollBinding
{
    public const string BindingTypeName = "OpenTabletArtist.Dynamics.PenScrollBinding";
    public const string FilterTypeName = "OpenTabletArtist.Dynamics.PenScrollFilter";

    /// <summary>The value the Scroll tab uses for "move the pen to scroll".</summary>
    public const string ScrollValue = "Pen";
    /// <summary>V36 item 45: the Scroll tab's "Move pen to go back / forward".</summary>
    public const string SwipeValue = "Swipe";

    public static bool IsSwipe(PluginSettingStore? store) => Is(store)
        && store!.Settings?.FirstOrDefault(x => x.Property == "Direction")?.GetValue<string>() == nameof(PenScrollAxes.Swipe);

    public static bool Is(PluginSettingStore? store) => store?.Path == BindingTypeName;

    /// <summary>A pen scroll binding with the given settings (defaults: both directions, Speed 50, page
    /// follows the pen).</summary>
    public static PluginSettingStore Make(int speed = PenScrollMath.DefaultSpeed, PenScrollAxes axes = PenScrollAxes.Both,
        bool invert = false)
    {
        var store = AuxKeyBinding.NewStore(BindingTypeName);
        store.Settings.Add(new PluginSetting("Speed", Math.Clamp(speed, PenScrollMath.MinSpeed, PenScrollMath.MaxSpeed)));
        store.Settings.Add(new PluginSetting("Direction", axes.ToString()));
        store.Settings.Add(new PluginSetting("Invert", invert));
        return store;
    }

    public static int ReadSpeed(PluginSettingStore? store) =>
        store?.Settings?.FirstOrDefault(s => s.Property == "Speed") is { HasValue: true } s
            ? Math.Clamp(s.GetValue<int>(), PenScrollMath.MinSpeed, PenScrollMath.MaxSpeed)
            : PenScrollMath.DefaultSpeed;

    /// <summary>Version 31 (GitHub issue #126): true when the page moves against the pen, like a mouse wheel
    /// (the Change window's "Reverse the direction"); false, the default, when the page follows the pen.</summary>
    public static bool ReadInvert(PluginSettingStore? store) =>
        store?.Settings?.FirstOrDefault(s => s.Property == "Invert") is { HasValue: true } s && s.GetValue<bool>();

    private static readonly IEnumerable<PluginSettingStore?> None = Array.Empty<PluginSettingStore?>();

    /// <summary>Every binding store of a profile, wherever it sits.</summary>
    public static IEnumerable<PluginSettingStore?> AllBindings(Profile profile) => AllBindings(profile.BindingSettings);

    /// <summary>Every binding store of a binding table, wherever it sits.</summary>
    public static IEnumerable<PluginSettingStore?> AllBindings(BindingSettings? b)
    {
        if (b == null) yield break;
        yield return b.TipButton;
        yield return b.EraserButton;
        yield return b.MouseScrollUp;
        yield return b.MouseScrollDown;
        foreach (var s in b.PenButtons ?? None) yield return s;
        // V36 item 45 (Grok Bot's review, 22 Dec 2026): a pen gesture saved only on a long press needs its movement filter too.
        foreach (var s in b.PenButtonLongPress ?? None) yield return s;
        // V36 item 71: a radial menu (or a pen gesture) saved only on a double press needs its filter too, and shares the tablet's one menu.
        foreach (var s in b.PenButtonDoublePress ?? None) yield return s;
        // V36 item 79: same for a triple press.
        foreach (var s in b.PenButtonTriplePress ?? None) yield return s;
        foreach (var s in b.AuxButtons ?? None) yield return s;
        foreach (var s in b.MouseButtons ?? None) yield return s;
        foreach (var w in b.WheelBindings ?? Enumerable.Empty<WheelBindingSettings>())
        {
            if (w == null) continue;
            yield return w.ClockwiseRotation;
            yield return w.CounterClockwiseRotation;
            foreach (var s in w.WheelButtons ?? None) yield return s;
        }
    }

    public static bool IsUsed(Profile profile) => AllBindings(profile).Any(Is);

    /// <summary>The pen scroll filter is in the profile (enabled, once) exactly while a pen scroll binding
    /// is; otherwise our filter store is removed. Never touches other filters. Returns true if it changed
    /// anything.</summary>
    public static bool SyncFilter(Profile profile)
    {
        if (profile.Filters == null) return false;
        var existing = profile.Filters.OfType<PluginSettingStore>().Where(f => f.Path == FilterTypeName).ToList();
        bool changed = false;
        if (IsUsed(profile))
        {
            if (existing.Count == 0)
            {
                var filter = AuxKeyBinding.NewStore(FilterTypeName);
                filter.Enable = true;
                PenScrollBinding.SyncRotation(filter, profile);
                profile.Filters.Add(filter);
                return true;
            }
            foreach (var f in existing.Where(f => !f.Enable)) { f.Enable = true; changed = true; }
            foreach (var extra in existing.Skip(1)) { profile.Filters.Remove(extra); changed = true; }
            changed |= PenScrollBinding.SyncRotation(existing[0], profile);
        }
        else
        {
            foreach (var f in existing) { profile.Filters.Remove(f); changed = true; }
        }
        return changed;
    }

    /// <summary>V34 (Japanese user's report, 9 Dec 2026, Rotation 270°): the pen scroll and pen zoom filters get the
    /// Mapping page's rotation, so moving the pen up on a turned tablet scrolls up. Returns true if it changed.</summary>
    internal static bool SyncRotation(PluginSettingStore filter, Profile profile)
    {
        float rotation = profile.AbsoluteModeSettings?.Tablet?.Rotation ?? 0f;
        rotation = ((rotation % 360f) + 360f) % 360f;
        filter.Settings ??= new System.Collections.ObjectModel.ObservableCollection<PluginSetting>();
        var setting = filter.Settings.FirstOrDefault(x => x.Property == "Rotation");
        if (setting == null) { filter.Settings.Add(new PluginSetting("Rotation", rotation)); return true; }
        if (setting.HasValue && Math.Abs(setting.GetValue<float>() - rotation) < 0.001f) return false;
        setting.SetValue(rotation);
        return true;
    }
}
