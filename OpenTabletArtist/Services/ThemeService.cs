using System;
using Avalonia;
using Avalonia.Styling;

namespace OpenTabletArtist.Services;

/// <summary>
/// Appearance selection (#139): Light / Dark / System, plus the experimental "Anime" skin.
/// The choice is persisted via <see cref="AppSettings"/> and applied by setting
/// <see cref="Application.RequestedThemeVariant"/> — "System" maps to <see cref="ThemeVariant.Default"/>
/// (follows the OS). Brush resources switch automatically because consumers bind them with
/// DynamicResource (see Themes/Colors.axaml).
///
/// "Anime" is a custom <see cref="ThemeVariant"/> that <em>inherits from Light</em>: any key the
/// Anime theme dictionary doesn't define falls back to Light, so Fluent's native control resources
/// keep resolving and only our app brushes (backgrounds, glass, text, accent) + the backdrop image
/// are re-skinned. No runtime dictionary swapping needed.
/// </summary>
public static class ThemeService
{
    private const string Key = "Theme";

    public const string System = "System";
    public const string Light = "Light";
    public const string Dark = "Dark";
    public const string Anime = "Anime";
    public const string DarkSakura = "DarkSakura";
    public const string Custom = "Custom";
    /// <summary>Build O: a light grey skin laid out like Wacom Tablet Properties' pane (original colours,
    /// no Wacom artwork). Inherits Light.</summary>
    public const string Wacom = "Wacom";
    /// <summary>V32 (Digital Groceries, 1 Dec 2026: "I want brushed metal in dark and bright and a third theme made out of exotic
    /// figured wood looks" - then "two light and dark wooden themes as well as the two brushed metal"): four material looks.
    /// Each is a grey look driven by the Lightness slider like Graphite, with its own backdrop picture (drawn by
    /// tools/make_theme_textures.py, Assets/themes) behind the window and its greys leaning to the material's colour.</summary>
    public const string MetalLight = "MetalLight";
    public const string MetalDark = "MetalDark";
    public const string WoodLight = "WoodLight";
    public const string WoodDark = "WoodDark";
    public static bool IsMaterial(string choice) => choice is MetalLight or MetalDark or WoodLight or WoodDark;
    public static readonly ThemeVariant WacomVariant = new(Wacom, ThemeVariant.Light);

    /// <summary>The "Anime" skin variant. Inherits Light so unspecified keys (incl. all Fluent
    /// control resources) fall back to the Light theme rather than rendering unstyled.</summary>
    public static readonly ThemeVariant AnimeVariant = new(Anime, ThemeVariant.Light);

    /// <summary>The "Dark Sakura" skin variant (#241): the pink Sakura accent + falling petals over a
    /// dark scheme. Inherits Dark so surfaces + Fluent control resources resolve dark and text stays
    /// light over the dimmed cherry-blossom backdrop.</summary>
    public static readonly ThemeVariant DarkSakuraVariant = new(DarkSakura, ThemeVariant.Dark);

    /// <summary>The user-tunable "Custom" skin variant (parallel to Sakura). Inherits Dark so the base
    /// surfaces + Fluent control resources resolve dark and text stays legible over a photo backdrop.
    /// Its accent color and background image are overridden live from the Theme page
    /// (see <see cref="ViewModels.ThemeViewModel"/>).</summary>
    public static readonly ThemeVariant CustomVariant = new(Custom, ThemeVariant.Dark);

    /// <summary>The saved choice, or the default skin ("Anime"/Sakura) if none has been set. Sakura
    /// ships as the default appearance; users can switch to Light/Dark/System from the Theme page.</summary>
    public static string SavedChoice => AppSettings.Get(Key) ?? Wacom; // build O: Wacom-style light pane by default; an explicit saved choice (e.g. Dark) is kept

    /// <summary>Raised after a new choice has been persisted and applied. For anything holding per-skin
    /// state that has to be re-read when the skin changes — the gradient editor's glow list, which belongs
    /// to whichever blossom skin is current (#glow-darksakura).</summary>
    public static event Action? SkinChanged;

    /// <summary>Applies a choice to the running app and persists it.</summary>
    public static void Apply(string choice)
    {
        AppSettings.Set(Key, choice);
        if (Application.Current is { } app)
            app.RequestedThemeVariant = ToVariant(choice);
        LightnessService.ApplySaved();   // build R2: neutral themes follow the lightness slider
        SkinChanged?.Invoke();
    }

    /// <summary>Applies the persisted choice (call once at startup, before showing the window).</summary>
    public static void ApplySaved()
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = ToVariant(SavedChoice);
        LightnessService.ApplySaved();
    }

    private static ThemeVariant ToVariant(string choice) => choice switch
    {
        Light => ThemeVariant.Light,
        Dark => ThemeVariant.Dark,
        Anime => AnimeVariant,
        DarkSakura => DarkSakuraVariant,
        Custom => CustomVariant,
        Wacom => WacomVariant,
        MetalLight or WoodLight => LightnessService.LightVariant,
        MetalDark or WoodDark => LightnessService.DarkVariant,
        _ => ThemeVariant.Default, // System / unknown → follow the OS
    };

    /// <summary>Build O: true while the Wacom-style skin is active (the tablet page shows its pane chrome).</summary>
    public static bool IsWacom => SavedChoice == Wacom;
}
