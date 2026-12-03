using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OtdInterop;
using OpenTabletArtist.Domain;

namespace OpenTabletArtist.Services;

/// <summary>
/// Focus-apply path for Application-row bindings (v1 spike).
/// Polls the frontmost macOS bundle id; when it matches a listed app, live-applies that app's
/// BindingSettings onto the daemon. Otherwise restores All. Never writes OTD settings.json itself
/// (Save still persists All). Avoids mid-stroke SetSettings by skipping while the tip is down when
/// a pen sample source is available; otherwise documents residual risk.
/// </summary>
public sealed class PerAppBindingRuntime : IDisposable
{
    /// <summary>The process-wide runtime started by the shell (may be null off macOS or before start).</summary>
    public static PerAppBindingRuntime? Shared { get; set; }

    private readonly ISettingsCoordinator _settings;
    private readonly Func<string?> _activeTablet;
    private readonly Func<bool> _tipDown;
    private readonly DispatcherTimer _timer;
    private string? _appliedBundleId; // null = All is on the daemon
    private string? _pendingBundleId;
    // Version 14: per-pen overlay. Null = the main pen (no overlay).
    private string? _appliedPenKey;
    private string? _pendingPenKey;
    private bool _penPending;
    private DateTime _penFileStamp;
    private bool _busy;
    private bool _disposed;

    /// <summary>Last frontmost bundle id observed (for diagnostics / UI).</summary>
    public string? LastFrontmostBundleId { get; private set; }

    /// <summary>Bundle id whose bindings are currently on the daemon, or null for All.</summary>
    public string? AppliedBundleId => _appliedBundleId;

    /// <summary>V33 #305: the tablet whose settings are on the daemon now.</summary>
    public string? AppliedTablet => _appliedTablet;

    /// <summary>Version 14: the extra pen whose settings are on the daemon, or null for the main pen.</summary>
    public string? AppliedPenKey => _appliedPenKey;

    /// <summary>True while an app's or extra pen's bindings (not All) are on the daemon and in the workspace.</summary>
    public bool OverlayLive => _appliedBundleId != null || _appliedPenKey != null;

    /// <summary>Version 14: the last pen that came near the tablet (from the pen-dynamics plugin).</summary>
    public PenToolSignal? LastPen { get; private set; }

    public event Action? AppliedChanged;

    /// <summary>Version 14: a pen came near (raised on the UI thread with the tablet name). The Tablet page
    /// uses it to add a tile for a new pen.</summary>
    public event Action<string, PenToolSignal>? PenSeen;

    public PerAppBindingRuntime(ISettingsCoordinator settings, Func<string?> activeTablet, Func<bool> tipDown)
    {
        _settings = settings;
        _activeTablet = activeTablet;
        _tipDown = tipDown;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => _ = TickAsync();
    }

    public void Start()
    {
        if (_disposed || !OperatingSystem.IsMacOS()) return;
        if (!_timer.IsEnabled) _timer.Start();
    }

    public void Stop()
    {
        _timer.Stop();
    }

    /// <summary>Call before Save / Restore so the on-disk All profile is what the daemon holds.</summary>
    public async Task EnsureAllOnDaemonAsync()
    {
        if (_appliedBundleId == null && _pendingBundleId == null && _appliedPenKey == null && !_penPending) return;
        await ApplyTargetAsync(null, null).ConfigureAwait(true);
    }

    /// <summary>Re-evaluate now (e.g. after the user edits a listed app's bindings).</summary>
    public void Kick() => _ = TickAsync();

    private bool _reapply;

    /// <summary>Apply the current target again even if it hasn't changed (its saved settings did).</summary>
    public void Reapply()
    {
        // Only a live app or pen overlay needs it. Without an overlay the All stash may be older than the
        // profile, and re-applying would put that old All back.
        _reapply = OverlayLive;
        Kick();
    }

    private async Task TickAsync()
    {
        if (_busy || _disposed || !OperatingSystem.IsMacOS()) return;
        var front = MacFrontmostApp.FrontmostBundleId();
        LastFrontmostBundleId = front;
        var tablet = _activeTablet();
        if (string.IsNullOrEmpty(tablet)) return;

        string? target = null;
        if (!string.IsNullOrEmpty(front) && PerAppBindingStore.Find(tablet, front!) != null)
            target = front;

        // Version 14: which pen is near, and does it have its own settings?
        ReadPen(tablet);
        string? penTarget = null;
        if (LastPen is { } pen && PerPenStore.Find(tablet, pen.Key) != null)
            penTarget = pen.Key;

        if (string.Equals(target, _appliedBundleId, StringComparison.OrdinalIgnoreCase)
            && _pendingBundleId == null
            && penTarget == _appliedPenKey && !_penPending && !_reapply)
            return;

        // Defer while the tip is down so we don't SetSettings mid-stroke.
        if (_tipDown())
        {
            _pendingBundleId = target ?? "";
            _pendingPenKey = penTarget;
            _penPending = true;
            return;
        }

        _pendingBundleId = null;
        _pendingPenKey = null;
        _penPending = false;
        _reapply = false;
        await ApplyTargetAsync(target, penTarget).ConfigureAwait(true);
    }

    /// <summary>Reads the pen file when it changed and tells listeners about the pen.</summary>
    private void ReadPen(string tablet)
    {
        try
        {
            var path = PenToolSignal.FilePath;
            if (!System.IO.File.Exists(path)) return;
            var stamp = System.IO.File.GetLastWriteTimeUtc(path);
            if (stamp == _penFileStamp) return;
            _penFileStamp = stamp;
            if (PenToolSignal.Read(path) is not { } pen) return;
            var changed = LastPen?.Key != pen.Key;
            LastPen = pen;
            if (changed) AppLog.Info($"Pen: near the tablet: {pen.Format()} (key {pen.Key}).");
            if (AllBindings(tablet) is { } all)
            {
                var result = PerPenStore.Seen(tablet, pen, all, out var added);
                if (result == PerPenStore.SeenResult.BecameMainPen) AppLog.Info($"Pen: {pen.Key} is the main pen of {tablet}.");
                if (added != null) AppLog.Info($"Pen: added \"{added.DisplayName}\" ({added.Key}) to {tablet}.");
            }
            PenSeen?.Invoke(tablet, pen);
        }
        catch (Exception ex) { AppLog.Warn("Pen: couldn't read the pen file.", ex); }
    }

    internal async Task ApplyTargetAsync(string? bundleId, string? penKey)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var tablet = _activeTablet();
            var current = _settings.CurrentSettings;
            if (string.IsNullOrEmpty(tablet) || current is null) return;

            var clone = SettingsCodec.Clone(current);
            var profile = clone.Profiles.FirstOrDefault(p => p.Tablet == tablet);
            if (profile is null) return;

            // #74: the workspace still holds All here, so stash it before the first overlay replaces it.
            if (ShouldStashAllBeforeApply(_appliedBundleId, _appliedPenKey, bundleId, penKey))
                SyncAllBindings(tablet, profile.BindingSettings);

            // The clone currently may already hold a previous overlay. Rebuild BindingSettings from
            // the store / the All values we keep in sync via the editor (see SyncAllBindings).
            BindingSettings bindings;
            if (bundleId is null)
            {
                var allJson = AppSettings.Get(AllBindingsKey(tablet));
                if (!string.IsNullOrEmpty(allJson))
                {
                    try
                    {
                        bindings = Newtonsoft.Json.JsonConvert.DeserializeObject<BindingSettings>(allJson)
                                   ?? profile.BindingSettings;
                    }
                    catch { bindings = profile.BindingSettings; }
                }
                else bindings = profile.BindingSettings;
            }
            else
            {
                var app = PerAppBindingStore.Find(tablet, bundleId);
                if (app is null) return;
                bindings = PerAppBindingStore.CloneBindings(app.Bindings);
                // TASKS #15 (Digital Groceries, option B): Double Click Fix is per app; an app without its own value uses All's.
                bindings.DoubleClickFix = EffectiveDoubleClickFix(bindings.DoubleClickFix,
                    StashedAllBindings(tablet)?.DoubleClickFix ?? profile.BindingSettings.DoubleClickFix);
            }

            // TASKS #28: a key works only when All buttons is On. The switch empties All's own table; an
            // application's table keeps its bindings, so the driver is given nothing from it while the switch is Off.
            // (An Off key is already empty in the table, with its binding kept aside: see AuxKeyOffStore.)
            if (bundleId is not null && AppSettings.Get($"AuxEnabled:{tablet}") == "false")
            {
                bindings = PerAppBindingStore.CloneBindings(bindings);
                AuxKeyOffStore.ApplyAllButtons(bindings.AuxButtons, allButtonsOn: false);
            }

            // TASKS #29: a Touch Ring / Touch Strip works only when the main switch (Touch Rings) is On and its own
            // On/Off is On. Both switches empty All's own table; an application's table keeps its ring settings, so
            // the driver is given none of them for a ring that is Off (or for every ring while the main switch is Off).
            if (bundleId is not null && bindings.WheelBindings.Count > 0)
            {
                var empty = WheelOffStore.RingsToEmpty(bindings.WheelBindings.Count,
                    allRingsOn: AppSettings.Get($"WheelEnabled:{tablet}") != "false",
                    offRings: WheelOffStore.Load(tablet).Keys);
                if (empty.Count > 0)
                {
                    bindings = PerAppBindingStore.CloneBindings(bindings);
                    WheelOffStore.Clear(bindings.WheelBindings, empty);
                }
            }

            // Version 14: an extra pen's own tip / eraser / side-button settings win over All and the app.
            if (penKey is not null && PerPenStore.Find(tablet, penKey) is { } pen)
            {
                bindings = PerAppBindingStore.CloneBindings(bindings);
                PenBindings.Overlay(bindings, PerAppBindingStore.CloneBindings(pen.Bindings));
            }
            else penKey = null;

            // V29 #170: the tablet has ONE radial menu; an application's or pen's table never brings its own.
            if ((bundleId is not null || penKey is not null)
                && RadialMenuShare.Current(tablet, StashedAllBindings(tablet)) is { } oneMenu
                && RadialMenuShare.Differs(bindings, oneMenu))
            {
                bindings = PerAppBindingStore.CloneBindings(bindings);
                RadialMenuShare.Unify(bindings, oneMenu);
            }
            // V33 #305: the one menu, with the slices this application has its own action for.
            if (bundleId is not null && RadialMenuShare.AppKey(bundleId) is { } appKey)
            {
                var mine = PerAppBindingStore.CloneBindings(bindings);
                if (RadialMenuShare.ResolveForApp(mine, appKey) > 0) bindings = mine;
            }

            profile.BindingSettings = bindings;
            var outcome = await _settings.ApplySettingsAsync(clone).ConfigureAwait(true);
            if (!outcome.IsLive) return;
            _appliedBundleId = bundleId;
            _appliedPenKey = penKey;
            _appliedTablet = tablet;
            AppliedChanged?.Invoke();
        }
        catch (Exception ex)
        {
            AppLog.Warn("Per-app binding apply failed.", ex);
        }
        finally { _busy = false; }
    }

    public static string AllBindingsKey(string tablet) => $"PerAppAllBindings:{tablet}";

    /// <summary>#74: going from All to an app or extra pen. The workspace holds All only at that moment.</summary>
    internal static bool ShouldStashAllBeforeApply(string? appliedBundleId, string? appliedPenKey,
        string? targetBundleId, string? targetPenKey) =>
        appliedBundleId == null && appliedPenKey == null && (targetBundleId != null || targetPenKey != null);

    /// <summary>#74: the editor may copy its profile into the All stash only when no overlay is live,
    /// otherwise it would store the front app's bindings as All (e.g. Finder's Left click at launch).</summary>
    internal static bool EditorProfileIsAll(PerAppBindingRuntime? runtime) => runtime?.OverlayLive != true;

    /// <summary>The stashed All binding table, or null when none is stored or it can't be read.</summary>
    /// <summary>V28 (review before release): the document with the All bindings put back on the tablet that has an
    /// application's or extra pen's overlay. Used for the unsaved snapshot at a system quit, so a quit with Photoshop in
    /// front keeps the All settings, not Photoshop's bindings as All. Only that tablet: overlays touch only the active
    /// tablet, and another tablet's stash can be older than its settings (second review). Changes
    /// <paramref name="settings"/> (pass a copy) and returns it.</summary>
    internal static Settings WithAllBindings(Settings settings, string? overlayTablet)
    {
        if (string.IsNullOrEmpty(overlayTablet) || StashedAllBindings(overlayTablet) is not { } all) return settings;
        foreach (var profile in settings.Profiles)
            if (profile.Tablet == overlayTablet) profile.BindingSettings = all;
        return settings;
    }

    /// <summary>The tablet whose bindings are an overlay right now, or null when All is on the driver.</summary>
    public string? OverlayTablet => OverlayLive ? _appliedTablet : null;
    private string? _appliedTablet;

    /// <summary>For the quit snapshot: <see cref="WithAllBindings"/> for the tablet with the live overlay.</summary>
    public Settings AsAll(Settings settings) => WithAllBindings(settings, OverlayTablet);

    internal static BindingSettings? StashedAllBindings(string tablet)
    {
        var allJson = AppSettings.Get(AllBindingsKey(tablet));
        if (string.IsNullOrEmpty(allJson)) return null;
        try { return Newtonsoft.Json.JsonConvert.DeserializeObject<BindingSettings>(allJson); }
        catch { return null; }
    }

    /// <summary>The All binding table (kept in sync by the editor), else the live profile's.</summary>
    private BindingSettings? AllBindings(string tablet)
    {
        var allJson = AppSettings.Get(AllBindingsKey(tablet));
        if (!string.IsNullOrEmpty(allJson))
        {
            try
            {
                if (Newtonsoft.Json.JsonConvert.DeserializeObject<BindingSettings>(allJson) is { } b) return b;
            }
            catch { /* fall back to the profile */ }
        }
        return _settings.CurrentSettings?.Profiles.FirstOrDefault(p => p.Tablet == tablet)?.BindingSettings;
    }

    /// <summary>TASKS #15: a profile's own Double Click Fix, or All's when it has none.</summary>
    internal static int? EffectiveDoubleClickFix(int? own, int? all) => own ?? all;

    /// <summary>Persist the All binding table whenever the user edits All (so focus-restore is accurate
    /// even if the workspace draft briefly held an overlay).</summary>
    public static void SyncAllBindings(string tablet, BindingSettings bindings) =>
        AppSettings.Set(AllBindingsKey(tablet),
            Newtonsoft.Json.JsonConvert.SerializeObject(PerAppBindingStore.CloneBindings(bindings)));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }
}
