using System;
using System.Collections.Generic;
using System.Linq;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>
/// App side of the radial menu (TASKS #42): a pen button or ExpressKey binding whose "Menu" setting holds the
/// whole menu as JSON (<see cref="RadialMenuJson"/>). Because the menu is part of the binding, it is saved with
/// the tablet's settings, follows per-application and per-pen tables, Save as default, Revert and the settings
/// backup with no store of its own. Plugin types <c>OpenTabletArtist.Dynamics.RadialMenuBinding</c> and
/// <c>RadialMenuFilter</c> (the filter keeps the pen tip from the app under the menu).
/// </summary>
public static class RadialMenuBinding
{
    public const string BindingTypeName = "OpenTabletArtist.Dynamics.RadialMenuBinding";
    public const string FilterTypeName = "OpenTabletArtist.Dynamics.RadialMenuFilter";
    public const string MenuProperty = "Menu";
    /// <summary>V30 build 4: the plugin's NoPalette (pressing the button twice does not open the colour palette).</summary>
    public const string NoPaletteProperty = "NoPalette";
    /// <summary>V32 (Digital Groceries, 2 Dec 2026): the plugin's NoMenu - the button opens the colour palette alone, with one press.</summary>
    public const string NoMenuProperty = "NoMenu";

    private static bool Flag(PluginSettingStore? store, string property) =>
        store?.Settings?.FirstOrDefault(s => s.Property == property)?.GetValue<bool>() ?? false;

    public static bool Is(PluginSettingStore? store) => store?.Path == BindingTypeName;

    public static PluginSettingStore Make(RadialMenuDef? menu = null)
    {
        var store = AuxKeyBinding.NewStore(BindingTypeName);
        store.Settings.Add(new PluginSetting(MenuProperty, RadialMenuJson.Serialize(menu ?? RadialMenuDefaults.Create(Services.Localizer.Te))));
        return store;
    }

    public static PluginSettingStore Make(string? menuJson) => Make(RadialMenuJson.Parse(menuJson));

    /// <summary>The menu in a radial-menu binding (the default menu when it has none or it can't be read).</summary>
    public static RadialMenuDef ReadMenu(PluginSettingStore? store) =>
        RadialMenuJson.Parse(ReadMenuJson(store));

    /// <summary>V30 build 4: does pressing this radial-menu button twice open the colour palette? (Yes unless NoPalette is set.)</summary>
    public static bool OpensPalette(PluginSettingStore? store) =>
        Is(store) && (IsPaletteOnly(store) || !Flag(store, NoPaletteProperty));

    /// <summary>V32 2 Dec 2026: does this button open the colour palette alone (one press, no radial menu)?</summary>
    public static bool IsPaletteOnly(PluginSettingStore? store) => Is(store) && Flag(store, NoMenuProperty);

    /// <summary>V32 2 Dec 2026: does this button open the radial menu (a palette-only button does not)?</summary>
    public static bool OpensMenu(PluginSettingStore? store) => Is(store) && !IsPaletteOnly(store);

    /// <summary>V32 2 Dec 2026: a button that opens the colour palette alone, with one press. The menu JSON rides along because the
    /// palette's colours and size live in it.</summary>
    public static PluginSettingStore PaletteOnly(string? menuJson)
    {
        var store = Make(menuJson);
        store.Settings.Add(new PluginSetting(NoMenuProperty, true));
        return store;
    }

    /// <summary>A copy of a radial-menu binding with the palette on or off (the menu kept).</summary>
    public static PluginSettingStore WithPalette(PluginSettingStore store, bool palette)
    {
        var copy = Make(ReadMenuJson(store));
        if (!palette) copy.Settings.Add(new PluginSetting(NoPaletteProperty, true));
        return copy;
    }

    public static string? ReadMenuJson(PluginSettingStore? store) =>
        Is(store) ? store!.Settings?.FirstOrDefault(s => s.Property == MenuProperty)?.GetValue<string>() : null;

    public static IEnumerable<PluginSettingStore?> AllBindings(Profile profile) =>
        PenScrollBinding.AllBindings(profile);

    public static bool IsUsed(Profile profile) => AllBindings(profile).Any(Is);

    private static string Canonical(string? json) => RadialMenuJson.Serialize(RadialMenuJson.Parse(json));

    /// <summary>Does a radial-menu binding in this binding table hold exactly this menu?</summary>
    public static bool AnyUses(BindingSettings? bindings, string menuJson)
    {
        var want = Canonical(menuJson);
        return PenScrollBinding.AllBindings(bindings).Any(s => Is(s) && Canonical(ReadMenuJson(s)) == want);
    }

    /// <summary>Give every radial-menu binding that holds <paramref name="oldJson"/> the menu <paramref name="newJson"/>
    /// (the same menu may be on several buttons). Returns how many were changed.</summary>
    public static int ReplaceMenu(BindingSettings? bindings, string oldJson, string newJson)
    {
        var want = Canonical(oldJson);
        var replacement = Canonical(newJson);
        int n = 0;
        foreach (var store in PenScrollBinding.AllBindings(bindings))
        {
            if (!Is(store) || Canonical(ReadMenuJson(store)) != want) continue;
            var old = store!.Settings.FirstOrDefault(s => s.Property == MenuProperty);
            if (old != null) store.Settings.Remove(old);
            store.Settings.Add(new PluginSetting(MenuProperty, replacement));
            n++;
        }
        return n;
    }

    /// <summary>The radial menu filter is in the profile (enabled, once) exactly while a radial-menu binding is.</summary>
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

    /// <summary>A short summary for the binding card: "Radial menu: Undo, Redo, Copy" - the first three slices.
    /// #251 S1: no "…" after them any more. In the pen's BUTTON 2 box it read as text cut off ("Copy…"), and the
    /// mockup shows "Undo, Redo / Copy" with none. The whole menu is one click away (Change…).</summary>
    public static string Describe(RadialMenuDef menu, Func<string, string, string> te)
    {
        var names = menu.Slices.Where(s => s.IsSet && !string.IsNullOrWhiteSpace(s.Label)).Select(s => s.Label).ToList();
        var title = te("radial.title", "Radial menu");
        if (names.Count == 0) return title;
        var shown = string.Join(", ", names.Take(3));
        return $"{title}: {shown}";
    }
}
