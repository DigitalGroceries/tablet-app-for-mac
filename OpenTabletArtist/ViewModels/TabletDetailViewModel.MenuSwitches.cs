using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Newtonsoft.Json;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.ViewModels;

public partial class TabletDetailViewModel
{
    // ── V30 build 4 (Digital Groceries 24 Nov 2026 ~15:44, on the light-look picture of Tablet › Pen): the radial menu and the colour palette
    // "should never be grayed out. Use different way to show that they are not setup. Add a label next to then, a swithch with On on
    // one side and Off on the other. When the user turns the switch on the app should ask them what buttons should open this menu."
    // ~15:48: "Put the On/Off switches in the top right corner of the radial and palette menu", "Or outside next to that corner".
    // On: the page asks which pen button opens the menu (ChooseMenuButton, set by the view) and that button gets the radial menu.
    // The colour palette opens when the radial menu's button is pressed twice (the plugin's double press), so switching the palette
    // on with a button that doesn't open the radial menu gives that button the radial menu too; the dialog says so. Off: the radial
    // menu's buttons go back to what they did before it was switched on here (kept in the app settings), or to their own default;
    // the palette's Off keeps the radial menu and stops the double press opening the palette (the binding's NoPalette).
    // V32 (Digital Groceries, 2 Dec 2026: "When the On / Off switch for the Radial menu is turned off, it automatically turns Off the Colour
    // palette switch, so the user cant have just the Colour palette if they want." and "when I turn On the Colour palette button the turned
    // Off radial menyu switch turns On"): the two switches are now separate. A button can open the colour palette alone (the binding's
    // NoMenu, one press). Palette On on a button without the radial menu gives it the palette alone; Radial Off on a button that also
    // opens the palette keeps the palette there (now with one press); Radial On never switches the palette on by itself (NoPalette).

    /// <summary>The page asks which pen button opens a menu: the title, a line under it and the choices; returns the index of the
    /// chosen one, or null on Cancel. Set by the view; tests set their own.</summary>
    public Func<string, string, IReadOnlyList<string>, Task<int?>>? ChooseMenuButton { get; set; }

    [ObservableProperty] private bool _radialSwitchOn;
    [ObservableProperty] private bool _paletteSwitchOn;
    private bool _menuSwitchQuiet;

    public string RadialSwitchLabel => Localizer.Te("radial_spot.switch", "Radial menu");
    public string PaletteSwitchLabel => Localizer.Te("palette_spot.switch", "Colour palette");
    /// <summary>V30 build 5: the palette picture's tooltip and name (it opens the palette window).</summary>
    public string PaletteSpotTip => Localizer.Te("palette_editor.tip", "Click to choose your own colours");
    public string MenuSwitchOffText => Localizer.Te("tablet.switch.off", "Off");
    public string MenuSwitchOnText => Localizer.Te("tablet.switch.on", "On");

    /// <summary>The switches work when the page can write settings and the pen has a button.</summary>
    public bool CanSwitchMenus => _applyAction != null && (WorkingBindings().PenButtons?.Count ?? 0) > 0;

    partial void OnRadialSwitchOnChanged(bool value)
    {
        if (_menuSwitchQuiet) return;
        _ = value ? RadialOnAsync() : RadialOffAsync();
    }

    partial void OnPaletteSwitchOnChanged(bool value)
    {
        if (_menuSwitchQuiet) return;
        _ = value ? PaletteOnAsync() : PaletteOffAsync();
    }

    /// <summary>Set both switches from the table without asking anything (RefreshRadialSpot calls it).</summary>
    private void SyncMenuSwitches(OpenTabletDriver.Desktop.Profiles.BindingSettings bindings)
    {
        var pens = bindings.PenButtons ?? new PluginSettingStoreCollection();
        _menuSwitchQuiet = true;
        try
        {
            RadialSwitchOn = pens.Any(RadialMenuBinding.OpensMenu);
            PaletteSwitchOn = pens.Any(RadialMenuBinding.OpensPalette);
        }
        finally { _menuSwitchQuiet = false; }
        OnPropertyChanged(nameof(CanSwitchMenus));
    }

    private string PreviousKey(int button) => $"MenuSwitchPrevious:{_profile.Tablet}|{SelectedAppBundleId}|{SelectedPenKey}|{button}";

    private IReadOnlyList<string> PenButtonChoices(bool twice)
    {
        var pens = WorkingBindings().PenButtons;
        int n = pens?.Count ?? 0;
        // V32 2 Dec: "pressed twice" only where that button opens the radial menu; on any other button one press opens the palette.
        return Enumerable.Range(1, n).Select(i => twice && RadialMenuBinding.OpensMenu(pens![i - 1])
            ? Localizer.Te("menu_switch.button_twice", "Pen button {number}, pressed twice").Replace("{number}", i.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            : Localizer.Te("menu_switch.button", "Pen button {number}").Replace("{number}", i.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)).ToList();
    }

    private async Task<int?> AskButtonAsync(string title, string body, bool twice)
    {
        var choices = PenButtonChoices(twice);
        if (choices.Count == 0) return null;
        if (ChooseMenuButton == null) { AppLog.Warn("Menu switch: the page can't ask which pen button to use (no dialog), so nothing was changed."); return null; }
        var pick = await ChooseMenuButton(title, body, choices);
        return pick is int i && i >= 0 && i < choices.Count ? i + 1 : null;
    }

    /// <summary>Remember what pen button <paramref name="button"/> did before a menu switch took it, so Off can give it back.</summary>
    private void RememberBefore(int button)
    {
        try
        {
            var store = WorkingBindings().PenButtons?.ElementAtOrDefault(button - 1);
            if (store == null || RadialMenuBinding.Is(store)) return;   // nothing worth keeping, or it already opens the menu
            AppSettings.Set(PreviousKey(button), JsonConvert.SerializeObject(store));
        }
        catch (Exception ex) { AppLog.Warn($"Menu switch: could not remember what pen button {button} did before.", ex); }
    }

    /// <summary>What pen button <paramref name="button"/> goes back to when the radial menu is switched off: what it did before the
    /// switch took it, else its own default.</summary>
    private PluginSettingStore BeforeOrDefault(int button)
    {
        try
        {
            if (AppSettings.Get(PreviousKey(button)) is { Length: > 0 } json
                && JsonConvert.DeserializeObject<PluginSettingStore>(json) is { } kept && !RadialMenuBinding.Is(kept))
                return kept;
        }
        catch (Exception ex) { AppLog.Warn($"Menu switch: what pen button {button} did before could not be read; it gets its default.", ex); }
        return PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.PenButton, button);
    }

    private void AfterMenuSwitch()
    {
        RefreshRadialSpot();
        RefreshPenSwitchRows();
    }

    private async Task RadialOnAsync()
    {
        // Let the switch's own change finish first: putting it back (Cancel, read-only page) from inside that change is
        // ignored by the two-way binding, so the switch would show On with nothing on.
        await Task.Yield();
        try
        {
            if (!CanSwitchMenus) { AfterMenuSwitch(); return; }
            var button = await AskButtonAsync(
                Localizer.Te("menu_switch.radial_title", "Which pen button opens the radial menu?"),
                Localizer.Te("menu_switch.radial_body", "Press that button and the radial menu opens where the pen is."), twice: false);
            if (button is not int n) { AppLog.Info("Radial menu switch: cancelled, it stays off."); AfterMenuSwitch(); return; }
            var had = WorkingBindings().PenButtons?.ElementAtOrDefault(n - 1);
            if (RadialMenuBinding.IsPaletteOnly(had))
            {
                // the button already opens the palette: now one press opens the radial menu and two presses the palette
                AppLog.Info($"Radial menu switch: on, with pen button {n} (its colour palette now opens with two presses).");
                await ApplyPenSwitchBindingAsync(PenSwitchKind.PenButton, n, RadialMenuBinding.WithPalette(had!, true));
            }
            else
            {
                RememberBefore(n);
                AppLog.Info($"Radial menu switch: on, with pen button {n} (the colour palette switch is left as it was).");
                await ApplyPenSwitchBindingAsync(PenSwitchKind.PenButton, n,
                    RadialMenuBinding.WithPalette(RadialMenuBinding.Make(RadialPreview?.CurrentJson()), false));
            }
        }
        catch (Exception ex) { AppLog.Warn("Radial menu switch: switching it on failed.", ex); }
        AfterMenuSwitch();
    }

    private async Task RadialOffAsync()
    {
        // Let the switch's own change finish first: putting it back (Cancel, read-only page) from inside that change is
        // ignored by the two-way binding, so the switch would show On with nothing on.
        await Task.Yield();
        try
        {
            if (!CanSwitchMenus) { AfterMenuSwitch(); return; }
            var pens = WorkingBindings().PenButtons;
            var openers = Enumerable.Range(1, pens?.Count ?? 0).Where(i => RadialMenuBinding.OpensMenu(pens![i - 1])).ToList();
            foreach (var n in openers)
            {
                var store = WorkingBindings().PenButtons![n - 1];
                if (RadialMenuBinding.OpensPalette(store))
                {
                    // V32 2 Dec: the palette stays on this button, now with one press
                    await ApplyPenSwitchBindingAsync(PenSwitchKind.PenButton, n, RadialMenuBinding.PaletteOnly(RadialMenuBinding.ReadMenuJson(store)));
                    continue;
                }
                await ApplyPenSwitchBindingAsync(PenSwitchKind.PenButton, n, BeforeOrDefault(n));
                AppSettings.Set(PreviousKey(n), "");
            }
            AppLog.Info($"Radial menu switch: off; pen button(s) {string.Join(", ", openers)} went back to what they did before.");
        }
        catch (Exception ex) { AppLog.Warn("Radial menu switch: switching it off failed.", ex); }
        AfterMenuSwitch();
    }

    private async Task PaletteOnAsync()
    {
        // Let the switch's own change finish first: putting it back (Cancel, read-only page) from inside that change is
        // ignored by the two-way binding, so the switch would show On with nothing on.
        await Task.Yield();
        try
        {
            if (!CanSwitchMenus) { AfterMenuSwitch(); return; }
            var button = await AskButtonAsync(
                Localizer.Te("menu_switch.palette_title", "Which pen button opens the colour palette?"),
                Localizer.Te("menu_switch.palette_body_v32", "On a button that opens the radial menu, the colour palette opens when you press it twice. On any other button, one press opens the colour palette."),
                twice: true);
            if (button is not int n) { AppLog.Info("Colour palette switch: cancelled, it stays off."); AfterMenuSwitch(); return; }
            var store = WorkingBindings().PenButtons?.ElementAtOrDefault(n - 1);
            if (RadialMenuBinding.OpensMenu(store))
            {
                await ApplyPenSwitchBindingAsync(PenSwitchKind.PenButton, n, RadialMenuBinding.WithPalette(store!, true));
                AppLog.Info($"Colour palette switch: on, pen button {n} pressed twice.");
            }
            else
            {
                // V32 2 Dec: the palette alone on this button - the radial menu switch is left as it was
                RememberBefore(n);
                await ApplyPenSwitchBindingAsync(PenSwitchKind.PenButton, n, RadialMenuBinding.PaletteOnly(RadialPreview?.CurrentJson()));
                AppLog.Info($"Colour palette switch: on, pen button {n} (one press, the colour palette alone).");
            }
        }
        catch (Exception ex) { AppLog.Warn("Colour palette switch: switching it on failed.", ex); }
        AfterMenuSwitch();
    }

    private async Task PaletteOffAsync()
    {
        // Let the switch's own change finish first: putting it back (Cancel, read-only page) from inside that change is
        // ignored by the two-way binding, so the switch would show On with nothing on.
        await Task.Yield();
        try
        {
            if (!CanSwitchMenus) { AfterMenuSwitch(); return; }
            var pens = WorkingBindings().PenButtons;
            for (int i = 1; i <= (pens?.Count ?? 0); i++)
            {
                var store = WorkingBindings().PenButtons![i - 1];
                if (RadialMenuBinding.IsPaletteOnly(store))
                {
                    // V32 2 Dec: a palette-only button goes back to what it did before
                    await ApplyPenSwitchBindingAsync(PenSwitchKind.PenButton, i, BeforeOrDefault(i));
                    AppSettings.Set(PreviousKey(i), "");
                }
                else if (RadialMenuBinding.OpensPalette(store))
                    await ApplyPenSwitchBindingAsync(PenSwitchKind.PenButton, i, RadialMenuBinding.WithPalette(store!, false));
            }
            AppLog.Info("Colour palette switch: off (pressing the radial menu's button twice no longer opens it).");
        }
        catch (Exception ex) { AppLog.Warn("Colour palette switch: switching it off failed.", ex); }
        AfterMenuSwitch();
    }
}
