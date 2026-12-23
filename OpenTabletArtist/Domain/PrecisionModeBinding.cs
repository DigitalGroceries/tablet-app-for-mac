using System;
using System.Linq;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>V36 item 23 (a forum request passed on by Digital Groceries 21 Dec 2026; window approved 23 Dec): app side of precision mode. Builds and
/// reads the binding store by path (the app doesn't reference the plugin: <c>OpenTabletArtist.Dynamics.PrecisionModeBinding</c> and
/// <c>PrecisionModeFilter</c>), and keeps the filter in the profile exactly while a precision mode binding exists.</summary>
public static class PrecisionModeBinding
{
    public const string BindingTypeName = "OpenTabletArtist.Dynamics.PrecisionModeBinding";
    public const string FilterTypeName = "OpenTabletArtist.Dynamics.PrecisionModeFilter";

    /// <summary>The Scroll tab's "Precision mode (finer pointer)".</summary>
    public const string Value = "Precision";
    public const string HowHold = "Hold", HowToggle = "Toggle";

    public static bool Is(PluginSettingStore? store) => store?.Path == BindingTypeName;

    public static PluginSettingStore Make(float factor = PrecisionMath.DefaultFactor, bool toggle = false)
    {
        var store = AuxKeyBinding.NewStore(BindingTypeName);
        store.Settings.Add(new PluginSetting("Factor", PrecisionMath.ClampFactor(factor)));
        store.Settings.Add(new PluginSetting("How", toggle ? HowToggle : HowHold));
        return store;
    }

    public static float ReadFactor(PluginSettingStore? store) =>
        store?.Settings?.FirstOrDefault(s => s.Property == "Factor") is { HasValue: true } s
            ? PrecisionMath.ClampFactor(s.GetValue<float>())
            : PrecisionMath.DefaultFactor;

    public static bool ReadToggle(PluginSettingStore? store) =>
        PrecisionMath.IsToggle(store?.Settings?.FirstOrDefault(s => s.Property == "How")?.GetValue<string>());

    public static bool IsUsed(Profile profile) => PenScrollBinding.AllBindings(profile).Any(Is);

    /// <summary>The precision mode filter is in the profile (enabled, once) exactly while a precision mode binding is; otherwise our filter
    /// store is removed. Never touches other filters. Returns true if it changed anything.</summary>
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
                profile.Filters.Add(filter);
                return true;
            }
            foreach (var f in existing.Where(f => !f.Enable)) { f.Enable = true; changed = true; }
            foreach (var extra in existing.Skip(1)) { profile.Filters.Remove(extra); changed = true; }
        }
        else
        {
            foreach (var f in existing) { profile.Filters.Remove(f); changed = true; }
        }
        return changed;
    }
}
