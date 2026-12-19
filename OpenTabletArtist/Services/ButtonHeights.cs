using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace OpenTabletArtist.Services;

/// <summary>Digital Groceries 19 Dec 2026 (test build 3a5): "Why would the buttons have different hight?", "Taller = more 3d = better",
/// and "the witches that move left to right are not push push buttons". Push buttons come in two heights only: the tabs and Home's
/// link tiles are tall (NavTabHeight / NavButtonHeight / .homeLink, 48), and every other push button with words on it is at
/// least <see cref="Standard"/> high. Slide switches, icon buttons, colour swatches, link-style text and buttons drawn at their
/// own fixed size keep their size.</summary>
public static class ButtonHeights
{
    public const double Standard = 36;

    static readonly string[] KeepOwnSize = { "flat", "pathLink", "ringCentre", "homeLink", "wacomPlusMinus", "wacomArrow" };
    static readonly string[] KeepOwnTheme = { "LinkButton", "SearchResultButton", "SunkenSliderClickArea", "WacomTile" };

    /// <summary>Pure, unit-tested: does this push button get the standard height?</summary>
    public static bool ShouldBeStandard(bool isRadioOrToggle, string[] classes, string? themeKey, object? content,
        double height, double minHeight)
    {
        if (classes.Any(c => KeepOwnSize.Contains(c))) return false;
        if (themeKey != null && KeepOwnTheme.Contains(themeKey)) return false;
        if (isRadioOrToggle && !classes.Contains("penEndChip") && themeKey != "ModifierToggle") return false;
        if (!double.IsNaN(height)) return false;          // drawn at its own fixed size
        if (minHeight >= Standard) return false;
        return content is string || content is TextBlock
            || (content is Panel p && p.Children.OfType<TextBlock>().Any() && !p.Children.OfType<Avalonia.Layout.Layoutable>().Any(c => c is not TextBlock && c is not Avalonia.Controls.Shapes.Shape && c is not Image && c is not Border));
    }

    static string? ThemeKey(Control c)
    {
        if (c.Theme == null) return null;
        foreach (var key in KeepOwnTheme.Concat(new[] { "ModifierToggle" }))
            if (Application.Current?.TryFindResource(key, out var r) == true && ReferenceEquals(r, c.Theme)) return key;
        return "other";
    }

    static bool _installed;

    /// <summary>Once per process: ToggleButton and RadioButton are Buttons too, so one handler sees them all.</summary>
    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        Control.LoadedEvent.AddClassHandler<Button>((b, _) => Apply(b, b is ToggleButton));
    }

    static void Apply(Control b, bool radioOrToggle)
    {
        if (ShouldBeStandard(radioOrToggle, b.Classes.ToArray(), ThemeKey(b), (b as ContentControl)?.Content, b.Height, b.MinHeight))
            b.MinHeight = Standard;
    }
}
