using System;
using System.Collections.Generic;
using System.Linq;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.Domain;

/// <summary>
/// V36 item 64 (the owner 24 Dec 2026: "The ExpressKeys menu shows no Radial Menu or Colour palette options when searched. Add
/// them"): the app's own menus as search results in "Search tool or action", listed first when the words match. Picking one sets
/// the key or pen button to open that menu (AuxBinding.RadialMenu / AuxBinding.ColourPalette), not a keyboard shortcut.
/// </summary>
public static class OwnActions
{
    public const string RadialMarker = "own:radial", PaletteMarker = "own:palette";
    public static string Group => Localizer.Te("app.name", "Tablet App for Mac");

    public static AppAction Radial => new(Group, Localizer.Te("radial.title", "Radial menu"), AuxCombo.Unbound, RadialMarker);
    public static AppAction Palette => new(Group, Localizer.Te("palette_spot.switch", "Colour palette"), AuxCombo.Unbound, PaletteMarker);

    /// <summary>The binding an own action stands for, or null for an ordinary application action.</summary>
    public static AuxBinding? Binding(AppAction action) => action.Official switch
    {
        RadialMarker => AuxBinding.RadialMenu(null),
        PaletteMarker => AuxBinding.ColourPalette(null),
        _ => null,
    };

    public static bool IsOwn(AppAction action) => Binding(action) != null;

    private static readonly string[] RadialWords = { "radial", "pie", "menu", "wheel", "ring menu", "circle menu" };
    private static readonly string[] PaletteWords = { "palette", "colour", "color", "colours", "colors", "swatch", "swatches", "paint" };

    /// <summary>The own menus that match <paramref name="query"/> ("radial menu", "colour palette", "colors"...).</summary>
    public static IReadOnlyList<AppAction> Find(string? query)
    {
        var q = SettingSearch.Fold(query ?? "").Trim();
        if (q.Length < 3) return Array.Empty<AppAction>();
        bool Hits(string[] words) => words.Any(w => q.Contains(w, StringComparison.Ordinal) || w.StartsWith(q, StringComparison.Ordinal));
        var found = new List<AppAction>();
        if (Hits(RadialWords)) found.Add(Radial);
        if (Hits(PaletteWords)) found.Add(Palette);
        return found;
    }
}
