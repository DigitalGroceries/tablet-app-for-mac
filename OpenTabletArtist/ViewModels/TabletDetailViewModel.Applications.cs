using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletDriver.Desktop.Profiles;

namespace OpenTabletArtist.ViewModels;

/// <summary>Application-row (Wacom-style per-app binding profiles). Partial of
/// <see cref="TabletDetailViewModel"/>.</summary>
public partial class TabletDetailViewModel
{
    /// <summary>Null = All (or All other). Otherwise the selected app's bundle id.</summary>
    [ObservableProperty] private string? _selectedAppBundleId;

    /// <summary>Listed app tiles (not including All).</summary>
    public ObservableCollection<AppProfileTile> AppProfiles { get; } = new();

    /// <summary>True when at least one app profile exists — All's label becomes "All other".</summary>
    public bool HasAppProfiles => AppProfiles.Count > 0;

    /// <summary>All tile label: "All" or "All other".</summary>
    public string AllAppLabel => HasAppProfiles
        ? Localizer.T("tablet.app.all_other")
        : Localizer.T("tablet.app.all");

    /// <summary>Remove is enabled when a specific app tile is selected.</summary>
    public bool CanRemoveApp => !string.IsNullOrEmpty(SelectedAppBundleId);

    /// <summary>v1: Mapping / pressure stay on All; show a short note when editing an app.</summary>
    public bool ShowPerAppBindingsOnlyNote => !string.IsNullOrEmpty(SelectedAppBundleId);

    /// <summary>V30 build 5 (Digital Groceries 24 Nov 21:18-21:30, testing build 5: Tablet › Pen with "All" lit showed Button 1 as the radial menu,
    /// which was Photoshop's setting; "I did not move anythin. All I did was to open the app pages and take the screenshots", then
    /// "Photoshop"): the page is built again when you come back to Tablet, and its Application row lit "All" by default while the
    /// page still showed the chosen application's table. The lit tile now always follows the table shown (as the pen tiles do).</summary>
    public bool IsAllAppSelected => string.IsNullOrEmpty(SelectedAppBundleId);

    partial void OnSelectedAppBundleIdChanged(string? value)
    {
        foreach (var t in AppProfiles) t.IsSelected = t.BundleId == value;
        OnPropertyChanged(nameof(IsAllAppSelected));
        OnPropertyChanged(nameof(CanRemoveApp));
        OnPropertyChanged(nameof(ShowPerAppBindingsOnlyNote));
        // Rebuild ExpressKeys / pen / wheel rows from the selected table.
        RefreshBindingEditorsFromSelection();
    }

    /// <summary>Bindings the ExpressKeys / pen / ring editors should show and write.</summary>
    internal BindingSettings WorkingBindings()
    {
        // Version 14: an extra pen's own settings come first (its tile is only selectable on the Pen tool).
        if (!string.IsNullOrEmpty(SelectedPenKey)
            && PerPenStore.Find(_profile.Tablet ?? "", SelectedPenKey) is { } pen)
            return pen.Bindings;
        if (!string.IsNullOrEmpty(SelectedAppBundleId)
            && PerAppBindingStore.Find(_profile.Tablet ?? "", SelectedAppBundleId!) is { } app)
            return app.Bindings;
        return EditorAllBindings();
    }

    /// <summary>All's own table. #74: while another app's bindings are live, that is the stash, not the overlay.</summary>
    internal BindingSettings EditorAllBindings()
    {
        if (!PerAppBindingRuntime.EditorProfileIsAll(PerAppBindingRuntime.Shared)
            && PerAppBindingRuntime.StashedAllBindings(_profile.Tablet ?? "") is { } all)
            return all;
        return _profile.BindingSettings;
    }

    internal void LoadAppProfiles()
    {
        AppProfiles.Clear();
        foreach (var p in PerAppBindingStore.List(_profile.Tablet ?? ""))
        {
            var tile = AppProfileTile.From(p);
            tile.IsSelected = tile.BundleId == SelectedAppBundleId;
            AppProfiles.Add(tile);
        }
        OnPropertyChanged(nameof(HasAppProfiles));
        OnPropertyChanged(nameof(AllAppLabel));
        MigrateLegacyAppRingModes();
        // The cleared copies may be live already (an app or extra pen overlay), so put them on again.
        if (PerAppBindingStore.ClearCopiedDoubleClickFixOnce(_profile.Tablet ?? ""))
            PerAppBindingRuntime.Shared?.Reapply();
        // Keep All bindings stash fresh on first open, but never from a live app overlay (#74).
        if (PerAppBindingRuntime.EditorProfileIsAll(PerAppBindingRuntime.Shared))
            PerAppBindingRuntime.SyncAllBindings(_profile.Tablet ?? "", _profile.BindingSettings);
        ShareOneRadialMenu();
    }

    /// <summary>V29 #170: tables saved before the tablet had ONE radial menu (Digital Groceries' Photoshop and Affinity tables kept
    /// their own copies) get All's menu, once and quietly; each replaced menu is kept aside (RadialMenuShare.ReplacedKey).
    /// Idempotent: afterwards every table already holds it.</summary>
    internal void ShareOneRadialMenu()
    {
        var tablet = _profile.Tablet ?? "";
        if (RadialMenuShare.Current(tablet, EditorAllBindings()) is not { } one) return;
        if (RadialMenuShare.ShareToStores(tablet, one) > 0) PerAppBindingRuntime.Shared?.Reapply();
        // Grok's review (finding 2): All missed the last change; give it the tablet's menu once the page is up.
        if (RadialMenuShare.AllIsBehind(tablet) && _applyAction != null)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = ShareRadialMenuAsync(one, null));
    }

    /// <summary>Version 16 BETA 2: an app's table with ring modes written by Version 16 BETA 1 or earlier runs
    /// them backwards (see RingModeBinding.IsLegacy). Rewrite them from the app's mode list (or All's, which
    /// the app's table was copied from) so the app is right even before its tile is opened. Idempotent: a
    /// rewritten table is no longer legacy.</summary>
    internal void MigrateLegacyAppRingModes()
    {
        var tablet = _profile.Tablet ?? "";
        if (RingDowngrade.IsPrepared(tablet)) return;
        foreach (var app in PerAppBindingStore.List(tablet))
        {
            var copy = PerAppBindingStore.CloneBindings(app.Bindings);
            bool changed = false;
            for (int wi = 0; wi < copy.WheelBindings.Count; wi++)
            {
                var ws = copy.WheelBindings[wi];
                if (!RingModeBinding.IsLegacy(ws)) continue;
                var saved = AppSettings.Get($"RingModes:{tablet}:{wi}:app:{app.BundleId}");
                if (string.IsNullOrEmpty(saved)) saved = AppSettings.Get($"RingModes:{tablet}:{wi}");
                var modes = RingModeBinding.Load(ws, saved, null, null);
                changed |= RingModeBinding.Apply(ws, modes);
            }
            if (!changed) continue;
            PerAppBindingStore.SaveBindings(tablet, app.BundleId, copy);
            AppLog.Info($"Ring modes: {app.BundleId}'s table rewritten for Version 16 BETA 2 (ring directions).");
        }
    }

    private void RefreshBindingEditorsFromSelection()
    {
        // Reuse the existing refresh paths; they call WorkingBindings via the patched Effective* helpers.
        RefreshPenSwitchRows();
        // TASKS #15: the Double Click Fix slider belongs to the selected profile too (it used to keep
        // showing the previous profile's value, so All and every app looked like one shared value).
        LoadDoubleClickFixFromSelection();
        // ExpressKeys + wheels are rebuilt inside RefreshFromProfile's binding section — call the
        // narrow pieces we can reach without resetting mapping/dynamics.
        RebuildAuxButtonsFromWorking();
        RefreshWheels();
    }

    /// <summary>
    /// TASKS #212: the keys in the order they sit on the tablet, for the ExpressKeys page. <paramref name="keys"/> is in
    /// the driver's order (and stays so everywhere else: settings, the Intuos4's key displays and the live press all
    /// go by the driver's number). With a saved mapping the page shows them top to bottom as the user proved them, each
    /// numbered by its place; without one, nothing changes. <paramref name="upsideDown"/> = the tablet is turned round now.
    /// </summary>
    internal static List<ButtonBinding> KeysInPlace(IReadOnlyList<ButtonBinding> keys, KeyOrderMap? map, bool upsideDown)
    {
        if (map is not { HasAny: true })
        {
            foreach (var k in keys) { k.Place = 0; k.StartsNewGroup = false; }
            return keys.ToList();
        }
        var order = map.DisplayOrder(keys.Count, upsideDown);
        // Where a new group begins, counted in places. Turned round, the groups come in the opposite order too.
        var groups = map.Groups.Sum() == keys.Count ? map.Groups.ToList() : new List<int>();
        if (upsideDown != map.Flipped) groups.Reverse();
        var starts = new HashSet<int>();
        for (int g = 0, at = 0; g < groups.Count - 1; g++) { at += groups[g]; starts.Add(at); }
        var inPlace = new List<ButtonBinding>(keys.Count);
        for (int place = 0; place < order.Count; place++)
        {
            var key = keys[order[place]];
            key.Place = place + 1;
            key.StartsNewGroup = starts.Contains(place);
            inPlace.Add(key);
        }
        return inPlace;
    }

    private void RebuildAuxButtonsFromWorking()
    {
        var auxStores = EffectiveAuxStores();
        AuxButtonCount = auxStores.Count.ToString();
        var canEditAux = _applyAction != null && AuxButtonsEnabled;
        // TASKS #28: an Off key's table entry is empty; what it will do again once it is On is kept aside.
        var off = AuxKeyOffStore.Load(AuxKeyOffScope());
        var names = KeyNameStore.Load(KeyNameStore.ScopeOf(AuxKeyOffScope()));   // V33 #286
        var newAuxButtons = new System.Collections.Generic.List<ButtonBinding>();
        for (int i = 0; i < auxStores.Count; i++)
        {
            var store = AuxKeyOffStore.Shown(auxStores, off, i + 1);
            var binding = AuxKeyBinding.ReadBinding(store);
            // V33 #267 step 5: the key that toggles a dial's modes shows "Dial 1 toggle", and its editor offers it.
            var dial = DialOfKey(i);
            if (store?.Path == RingModeBinding.NextTypeName)
                binding = ToggleOf(RingModeBinding.WheelOf(store));
            var plainEdit = _editBinding;
            AuxBinding? toggle = dial is int dw ? ToggleOf(dw) : null;
            Func<AuxBinding, string, Task<AuxBinding?>>? edit = toggle != null && plainEdit != null
                ? async (b, t) => { using (BindingEditorContext.WheelToggleScope(toggle)) return await plainEdit(b, t); }
                : plainEdit;
            newAuxButtons.Add(new ButtonBinding(
                index: i + 1,
                binding: binding ?? AuxBinding.Unbound,
                isOtherBinding: binding == null,
                otherLabel: binding == null ? GetBindingName(store) : "",
                canEdit: canEditAux,
                applyBinding: ApplyAuxBindingAsync,
                editBinding: dial != null ? edit : _editBinding,
                keyOn: AuxKeyOffStore.IsOn(off, i + 1),
                allButtonsOn: AuxButtonsEnabled,
                applyKeyOn: SetAuxKeyOnAsync,
                customName: names.GetValueOrDefault(i + 1),
                applyName: SetAuxKeyNameAsync,
                actions: AppActions.For(SelectedAppBundleId)));   // V33 #287
        }
        AuxButtons = newAuxButtons;
        AuxButtonsInPlace = KeysInPlace(newAuxButtons, KeyOrderStore.Load(_profile.Tablet),
            Intuos4Oled.IsUpsideDown(_profile.AbsoluteModeSettings?.Tablet?.Rotation ?? 0));
        NoAuxButtons = newAuxButtons.Count == 0;
        ShowAuxControls = newAuxButtons.Count > 0 && _applyAction != null;
    }

    /// <summary>Select All (clears the app selection).</summary>
    [RelayCommand]
    private void SelectAllApp()
    {
        SelectedAppBundleId = null;
    }

    [RelayCommand]
    private void SelectAppProfile(string? bundleId)
    {
        if (string.IsNullOrEmpty(bundleId)) { SelectedAppBundleId = null; return; }
        SelectedAppBundleId = bundleId;
    }

    public async Task AddApplicationAsync(MacAppCandidate candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate.BundleId)) return;
        var tablet = _profile.Tablet ?? "";
        var isNew = PerAppBindingStore.Find(tablet, candidate.BundleId) == null;
        PerAppBindingStore.Add(tablet, candidate.BundleId, candidate.DisplayName, candidate.AppPath,
            _profile.BindingSettings);
        // TASKS #28: the new application starts as a copy of All, so All's Off keys are Off there too.
        if (isNew)
        {
            AuxKeyOffStore.CopyScope(AuxKeyOffStore.ScopeKey(tablet), AuxKeyOffStore.ScopeKey(tablet, appBundleId: candidate.BundleId));
            AuxKeyOffStore.CopyScope(PenButtonOffScopeOf(AuxKeyOffStore.ScopeKey(tablet)),
                PenButtonOffScopeOf(AuxKeyOffStore.ScopeKey(tablet, appBundleId: candidate.BundleId)));   // V36 item 68
        }
            KeyNameStore.CopyScope(KeyNameStore.ScopeOf(AuxKeyOffStore.ScopeKey(tablet)),
                KeyNameStore.ScopeOf(AuxKeyOffStore.ScopeKey(tablet, appBundleId: candidate.BundleId)));   // V33 #286
        LoadAppProfiles();
        SelectedAppBundleId = candidate.BundleId;
        PerAppBindingRuntime.Shared?.Kick();
    }

    [RelayCommand]
    private async Task RemoveSelectedAppAsync()
    {
        if (string.IsNullOrEmpty(SelectedAppBundleId)) return;
        await RemoveAppAsync(SelectedAppBundleId!);
    }

    /// <summary>V33 #297 (Digital Groceries 3 Dec 2026: "right click an application icon and delete / remove the app from the list"):
    /// removes any application in the row, after asking, whether or not it is the selected one. The − button uses it for the selected
    /// one. <paramref name="ask"/> false is for tests.</summary>
    public async Task<bool> RemoveAppAsync(string bundleId, bool ask = true)
    {
        if (string.IsNullOrEmpty(bundleId)) return false;
        var tablet = _profile.Tablet ?? "";
        var name = AppProfiles.FirstOrDefault(a => a.BundleId == bundleId)?.DisplayName ?? bundleId;
        if (ask && !await OpenTabletArtist.Helpers.Dialogs.ShowConfirmAsync(
                Localizer.T("tablet.app.remove_title"),
                Localizer.T("tablet.app.remove_body").Replace("{name}", name)))
            return false;
        PerAppBindingStore.Remove(tablet, bundleId);
        AuxKeyOffStore.Save(AuxKeyOffStore.ScopeKey(tablet, appBundleId: bundleId), new());
        AuxKeyOffStore.Save(PenButtonOffScopeOf(AuxKeyOffStore.ScopeKey(tablet, appBundleId: bundleId)), new());   // V36 item 68
        if (string.Equals(SelectedAppBundleId, bundleId, StringComparison.OrdinalIgnoreCase)) SelectedAppBundleId = null;
        LoadAppProfiles();
        PerAppBindingRuntime.Shared?.Kick();
        return true;
    }

    /// <summary>V33 #296 (Digital Groceries 3 Dec 2026: "rearrange the order of the applications by dragging the icons to where they
    /// want them"): puts the application at <paramref name="toIndex"/> in the row and keeps that order (it is saved with the
    /// settings, so it also goes into exported settings files). The selection stays as it was.</summary>
    public bool MoveApp(string bundleId, int toIndex)
    {
        if (!PerAppBindingStore.Move(_profile.Tablet ?? "", bundleId, toIndex)) return false;
        LoadAppProfiles();
        return true;
    }

    /// <summary>Write a binding change either to All (OTD profile) or to the selected app's store. V29 #170: a radial
    /// menu the change gives the table becomes the tablet's one menu, in every table; a button that just became a
    /// radial menu with the default menu gets the tablet's menu instead.</summary>
    internal async Task<bool> ApplyBindingMutationAsync(Action<BindingSettings> mutate)
    {
        var tablet = _profile.Tablet ?? "";
        var sharedBefore = RadialMenuShare.Current(tablet, EditorAllBindings());
        var before = RadialMenuShare.MenusByPosition(WorkingBindings());
        string? edited = null;
        var ok = await ApplyBindingMutationCoreAsync(b =>
        {
            mutate(b);
            edited = RadialMenuShare.IsRestoring ? null : RadialMenuShare.EditedMenu(before, b,
                sharedBefore, RadialMenuJson.Serialize(RadialMenuDefaults.Create(Localizer.Te)));
            if ((edited ?? sharedBefore) is { } one) RadialMenuShare.Unify(b, one);
        });
        if (ok && edited != null) await ShareRadialMenuAsync(edited, sharedBefore);
        return ok;
    }

    /// <summary>V29 #170: make <paramref name="json"/> the tablet's one radial menu: the All stash, every application's
    /// and pen's table, and the live All profile when it holds another menu; then the driver and an open menu follow.</summary>
    internal async Task<bool> ShareRadialMenuAsync(string json, string? before)
    {
        var tablet = _profile.Tablet ?? "";
        RadialMenuShare.ShareToStores(tablet, json);
        bool ok = true;
        if (RadialMenuShare.Differs(EditorAllBindings(), json))
        {
            ok = _applyAction != null && await ApplySettingsChange(p =>
            {
                RadialMenuShare.Unify(p.BindingSettings, json);
                PerAppBindingRuntime.SyncAllBindings(p.Tablet ?? "", p.BindingSettings);
            });
            // Grok's review (finding 2): All couldn't take it now, so the remembered menu wins until it can.
            if (!ok) AppLog.Warn("Radial menu: the shared menu could not be written to All yet; it will be at the next chance.");
        }
        RadialMenuShare.SetAllBehind(tablet, !ok);
        // Grok's second look (b): the menu IS saved (every application's and pen's table, and the remembered menu that wins
        // while All is behind), so the page treats it as saved; only All's own copy follows later.
        ok = true;
        PerAppBindingRuntime.Shared?.Reapply();
        if (before != null && RadialMenuShare.Canonical(before) != RadialMenuShare.Canonical(json))
            RadialMenuOverlay.ReplaceLive(AuxBinding.RadialMenu(before), AuxBinding.RadialMenu(json));
        return ok;
    }

    private async Task<bool> ApplyBindingMutationCoreAsync(Action<BindingSettings> mutate)
    {
        // Version 14: editing an extra pen writes to that pen's own settings.
        if (!string.IsNullOrEmpty(SelectedPenKey))
        {
            var tablet = _profile.Tablet ?? "";
            var pen = PerPenStore.Find(tablet, SelectedPenKey);
            if (pen is null) { AppLog.Warn($"Binding change refused: extra pen '{SelectedPenKey}' not found for '{tablet}'."); return false; }
            var copy = PerAppBindingStore.CloneBindings(pen.Bindings);
            mutate(copy);
            PerPenStore.SaveBindings(tablet, SelectedPenKey!, copy);
            RefreshBindingEditorsFromSelection();
            PerAppBindingRuntime.Shared?.Reapply();   // the pen may be live already
            return true;
        }
        if (!string.IsNullOrEmpty(SelectedAppBundleId))
        {
            var tablet = _profile.Tablet ?? "";
            var app = PerAppBindingStore.Find(tablet, SelectedAppBundleId!);
            if (app is null) { AppLog.Warn($"Binding change refused: application '{SelectedAppBundleId}' not found for '{tablet}'."); return false; }
            var copy = PerAppBindingStore.CloneBindings(app.Bindings);
            mutate(copy);
            PerAppBindingStore.SaveBindings(tablet, SelectedAppBundleId!, copy);
            RefreshBindingEditorsFromSelection();
            PerAppBindingRuntime.Shared?.Kick();
            return true;
        }
        // All — normal OTD apply, and keep the All stash in sync.
        return await ApplySettingsChange(p =>
        {
            mutate(p.BindingSettings);
            PerAppBindingRuntime.SyncAllBindings(p.Tablet ?? "", p.BindingSettings);
        });
    }
}

/// <summary>One Application-row tile (not All).</summary>
public sealed partial class AppProfileTile : ObservableObject
{
    public string BundleId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string AppPath { get; init; } = "";
    /// <summary>V30 build 5: this tile is lit when its table is the one the page shows (see TabletDetailViewModel.IsAllAppSelected).</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>V33 #297: the tile's right-click item, "Remove Photoshop from the list".</summary>
    public string RemoveMenuText => Services.Localizer.Te("tablet.app.menu_remove", "Remove {name} from the list").Replace("{name}", DisplayName);
    /// <summary>V33 #298: the right-click item that adds an application (on a tile and on the empty part of the row).</summary>
    public string AddMenuText => AddMenuLabel;
    public static string AddMenuLabel => Services.Localizer.Te("tablet.app.menu_add", "Add an application…");

    private Avalonia.Media.Imaging.Bitmap? _icon;
    private bool _iconRead;
    /// <summary>V33 #278: the application's own icon (<see cref="Services.MacAppIcon"/>), or null: then the tile keeps its drawn placeholder.</summary>
    public Avalonia.Media.Imaging.Bitmap? Icon
    {
        get
        {
            if (_iconRead) return _icon;
            _iconRead = true;
            if (Services.MacAppIcon.Png(BundleId, AppPath) is { Length: > 0 } png)
            {
                try { _icon = new Avalonia.Media.Imaging.Bitmap(new System.IO.MemoryStream(png)); }
                catch (Exception ex) { Services.AppLog.Warn($"Application row: the icon of {BundleId} could not be read.", ex); }
            }
            return _icon;
        }
    }

    public bool HasIcon => Icon != null;

    public static AppProfileTile From(PerAppProfile p) => new()
    {
        BundleId = p.BundleId,
        DisplayName = string.IsNullOrWhiteSpace(p.DisplayName) ? p.BundleId : p.DisplayName,
        AppPath = p.AppPath ?? "",
    };

}
