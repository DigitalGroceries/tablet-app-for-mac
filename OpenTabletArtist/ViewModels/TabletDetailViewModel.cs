using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Interop.Input;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using System.Numerics;
using OpenTabletArtist.Concurrency;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OtdInterop;

namespace OpenTabletArtist.ViewModels;

/// <summary>A tablet-page tab that a health-issue "Fix" can deep-link to (so the fix opens on the tab
/// that carries it, not the default About tab). See <see cref="TabletDetailViewModel.RequestTab"/>.</summary>
public enum TabletDetailTab
{
    PenBehavior,
    DisplayMapping,
    // Pen-page pivots targeted by the artist-pen-behavior health links (#artist-pen-health).
    PenInputs,
    PenDynamics,
    /// <summary>Tablet › Pen (tilt switch and pen button cards), R13.</summary>
    PenTilt,
    /// <summary>V30 #200 B2: Tablet › Functions › ExpressKeys (Home's "not set up" line).</summary>
    ExpressKeys,
    /// <summary>V30 #200 B3: Tablet › Functions › Touch Ring / Touch Strip (a ring or strip with nothing on it was used).</summary>
    Wheels,
}

/// <summary>One row of the Calibration tab's positional report (#460): the target it was captured for
/// (desktop px), the pixel-equivalent of where the uncorrected pen landed (<paramref name="Measured"/>),
/// that tap's on-screen error in px (<paramref name="Delta"/>, #461), the raw tablet coordinate the pen
/// reported, and the samples averaged for the tap. <paramref name="Measured"/>/<paramref name="Delta"/>
/// are "—" for legacy reports captured before the pixel-equivalent was recorded.</summary>
public sealed record CalibrationReportRow(string Index, string Target, string Measured, string Delta, string Raw, string Samples);

/// <summary>One choice in the Display Mapping tab's Rotation dropdown: the angle, and how it reads.
/// <c>None</c> rather than "0°" because not rotating is the normal state, not a measurement.</summary>
public sealed record RotationOption(int Degrees, string Label);

/// <summary>
/// View model for a single tablet's settings — the tabbed editor (Screen Mapping, Pen Switches,
/// ExpressKeys, Dynamics, Hover, Filters, JSON). Hosted either as an in-app page (the Tablets nav)
/// or in the focused Pen Dynamics dialog the tray opens. Delegate-based (apply / refresh / detection
/// probe / live pen input / calibrate) so the host wires it to the session.
/// </summary>
public partial class TabletDetailViewModel : ObservableObject, IDisposable
{
    private const string WinInkAbsoluteModePath = "VoiDPlugins.OutputMode.WinInkAbsoluteMode";
    private const string WinInkRelativeModePath = "VoiDPlugins.OutputMode.WinInkRelativeMode";
    // OTD's built-in output modes — used on macOS/Linux, where Windows Ink doesn't exist. Their type
    // names carry "Absolute"/"Relative", so the substring detection in RefreshFromProfile recognises
    // them exactly as it does the WinInk modes (#140).
    private const string NativeAbsoluteModePath = "OpenTabletDriver.Desktop.Output.AbsoluteMode";
    private const string NativeRelativeModePath = "OpenTabletDriver.Desktop.Output.RelativeMode";

    // The OTD mode path for a movement direction + Windows-Ink choice. Windows Ink (pressure/tilt via
    // VMulti) is the default on Windows; the "Don't use Windows Ink" toggle (#549) — and any non-Windows
    // host, where Windows Ink doesn't exist — selects OTD's native output instead. So all four
    // combinations are reachable: {Absolute, Relative} × {WinInk, native}.
    private static string ModePath(bool absolute, bool disableWinInk) =>
        !OperatingSystem.IsWindows() || disableWinInk
            ? (absolute ? NativeAbsoluteModePath : NativeRelativeModePath)
            : (absolute ? WinInkAbsoluteModePath : WinInkRelativeModePath);

    private Profile _profile;
    private Settings? _settings;
    private readonly Func<Settings, Task<SettingsApplyOutcome>>? _applyAction;

    /// <summary>Applies over a conflict the artist has chosen to overwrite (#906).</summary>
    private int _draftGeneration;

    /// <summary>Records that the user changed something, and returns the generation that change created.</summary>
    private int NoteDraftEdit() => ++_draftGeneration;

    /// <summary>
    /// Edits the user has made that have not been written into the settings yet, one bit per debounced
    /// group.
    ///
    /// The draft count answers "has anything changed since this apply started". This answers the other
    /// question, which turns out to matter just as much: "does the revision coming back contain
    /// everything the user has done". A slider moved a moment before a different, immediate edit is
    /// waiting in its own debounce and is in no revision at all — so adopting that immediate apply's
    /// result and refreshing would put the stored value back on screen and the pending edit would
    /// vanish in front of the user.
    ///
    /// UI thread only, like the generation counter.
    /// </summary>
    private DraftGroup _unsubmitted;

    [System.Flags]
    private enum DraftGroup
    {
        None = 0,
        Curve = 1,
        Hover = 2,
        WheelThreshold = 4,
        Size = 8,
        Touch = 16,
    }

    /// <summary>The user has edited <paramref name="group"/>; its persist has not run yet.</summary>
    private int NoteDraftEdit(DraftGroup group)
    {
        _unsubmitted |= group;
        return NoteDraftEdit();
    }

    /// <summary>
    /// <paramref name="group"/> is no longer waiting to be written.
    ///
    /// Called at the top of each persist, BEFORE its own guards. The bit means "an edit is waiting", and
    /// once the persist has run it is not waiting any more — whether or not the persist then decided
    /// there was anything to write. Clearing it after an early return leaves it set for the life of the
    /// editor, and a set bit silently stops all reconciliation: the app goes on working and simply stops
    /// taking up what it sent. Nothing would fail, which is what makes it worth being careful about.
    /// </summary>
    private void DraftSubmitted(DraftGroup group) => _unsubmitted &= ~group;
    // Opens the modal binding editor for a card's current binding + label; returns the chosen binding
    // (or Unbound on Clear), or null on Cancel. Provided by the host that has the owner window.
    private readonly Func<AuxBinding, string, Task<AuxBinding?>>? _editBinding;
    // Detection source — when provided, the banner + tablet-dependent actions live-update on each
    // data load (tablet plug/unplug, #177). Unsubscribed in Dispose so a cached page VM doesn't leak.
    private readonly IDeviceData? _deviceData;
    // Removes this tablet's saved profile (wired by the page host). Null in the tray dialog.
    private readonly Func<Task>? _forgetAction;
    // Opens the calibration overlay for the chosen options; the host supplies the owner window.
    // Null when calibration isn't available (the focused Pen Dynamics dialog hides Screen Mapping).
    private readonly Func<CalibrationOptions, Task>? _onCalibrate;
    // Navigates to the CONFIGS page — the config-override card's Review button on the ABOUT tab (#467).
    private readonly Action? _openConfigsPage;
    // Returns the freshly-reloaded settings together with this tablet's profile from within them, so
    // the VM can keep _settings and _profile coherent (the profile is a reference inside the settings).
    private readonly Func<Task<(Settings? Settings, Profile? Profile)>>? _refreshAction;
    // Probes whether this tablet is currently detected/connected (re-checked on open and on Refresh).
    private readonly Func<bool>? _isDetectedProbe;
    private readonly (float Width, float Height)? _tabletDigitizer;

    // External-change reconciliation: the same app-owned daemon can be edited by another client
    // (notably the OTD UX changing a mapping). The daemon pushes no "settings changed" event on a
    // successful apply, so the shell re-pulls (on window activation, TabletsChanged, and the poll) and
    // calls ReconcileExternalChange. When a reload diverges from what this editor holds we adopt it
    // silently — unless the user has an unsaved edit, where we stash it and surface a banner instead
    // of discarding their in-progress change.
    [ObservableProperty] private IReadOnlyList<DisplayInfo> _displays = [];
    [ObservableProperty] private int? _selectedDisplayNumber;

    /// <summary>The mapped screen area in desktop pixels, for the patches on the tablet drawing (19 Dec 2026).</summary>
    [ObservableProperty] private Avalonia.Rect? _patchFrame;

    /// <summary>Digital Groceries 19 Dec 2026: the list of screens beside the drawing, as clickable rows (see <see cref="DisplayRow"/>).</summary>
    [ObservableProperty] private System.Collections.Generic.IReadOnlyList<DisplayRow> _displayRows = Array.Empty<DisplayRow>();

    private void RebuildDisplayRows()
    {
        bool all = IsAllDisplaysMapped;
        var mapped = CurrentlyMappedNumber();
        DisplayRows = Displays.Select(d => new DisplayRow(d, all || d.Number == mapped, n =>
        {
            if (SelectedDisplayNumber == n && !IsAllDisplaysMapped) return;
            SelectedDisplayNumber = n;
        })).ToList();
    }

    partial void OnDisplaysChanged(System.Collections.Generic.IReadOnlyList<DisplayInfo> value)
    {
        RebuildDisplayRows();
        OnPropertyChanged(nameof(HasSeveralDisplays));
    }

    /// <summary>How the stored display mapping relates to the connected monitors, so the tab can flag an
    /// off-screen or custom mapping instead of silently rendering it. Recomputed via
    /// <see cref="RefreshTabletArea"/> on every mapping/display change.</summary>
    public DisplayMappingValidity MappingValidity => DisplayMappingApplier.ClassifyMapping(_profile, Displays);
    public bool ShowMappingOffScreen => MappingValidity == DisplayMappingValidity.OffScreen;
    public bool ShowMappingCustom => MappingValidity == DisplayMappingValidity.Custom;

    /// <summary>True when the tablet maps to the whole extended desktop (every monitor) — the "All displays"
    /// choice, which is Wacom's default "Full" screen area.</summary>
    public bool IsAllDisplaysMapped => DisplayMappingApplier.IsAllDisplays(_profile, Displays);

    /// <summary>Digital Groceries 19 Dec 2026: the One display / All displays switch. On = the whole desktop; switching it off maps the
    /// main screen (a click on a screen in the drawing maps that one and moves the switch off by itself).</summary>
    public bool AllDisplaysSwitch
    {
        get => IsAllDisplaysMapped;
        set
        {
            if (value == IsAllDisplaysMapped) return;
            if (value) _ = MapAllDisplays();
            else
            {
                AllDisplaysChosen = false;
                var one = Displays.FirstOrDefault(d => d.IsPrimary) ?? Displays.FirstOrDefault();
                if (one != null) SelectedDisplayNumber = one.Number;
            }
            OnPropertyChanged();
        }
    }

    /// <summary>Show the "All displays" choice only when there is more than one monitor to span.</summary>
    public bool HasSeveralDisplays => Displays.Count > 1;

    // The "All displays" choice is remembered per tablet (not just inferred from the stored rectangle), so
    // when a monitor is plugged in, unplugged or rearranged the whole-desktop mapping is re-applied to the new
    // layout instead of being left pointing at the old one.
    private string AllDisplaysKey => $"MapAllDisplays:{_profile.Tablet}";
    private bool AllDisplaysChosen
    {
        get => Services.AppSettings.Get(AllDisplaysKey) == "1";
        set => Services.AppSettings.Set(AllDisplaysKey, value ? "1" : "0");
    }

    /// <summary>Wacom's "Force Proportions" for the All displays mapping: keep the desktop's shape so circles
    /// stay round. On by default (it is how the artist's working OpenTabletDriver setup was mapped).</summary>
    public bool ForceProportions
    {
        get => Services.AppSettings.Get("AllDisplaysForceProportions") != "0";
        set
        {
            if (value == ForceProportions) return;
            Services.AppSettings.Set("AllDisplaysForceProportions", value ? "1" : "0");
            OnPropertyChanged();
            if (IsAllDisplaysMapped) _ = MapAllDisplays();   // re-fit the current whole-desktop mapping
        }
    }

    /// <summary>Map the tablet to the whole extended desktop (every monitor), like Wacom's "Full".</summary>
    [RelayCommand]
    private async Task MapAllDisplays()
    {
        if (_applyAction == null || _settings == null || Displays.Count == 0) return;
        AllDisplaysChosen = true;
        var force = ForceProportions;
        await _mappingApplyGate.RunAsync(() =>
            ApplySettingsChange(p => DisplayMappingApplier.ApplyAllDisplays(p, CurrentDigitizer(), Displays, force)));
        _suppressMappingApply = true;
        try { SelectedDisplayNumber = null; }   // no single monitor is "the" mapping any more
        finally { _suppressMappingApply = false; }
        OnPropertyChanged(nameof(IsAllDisplaysMapped));
        OnPropertyChanged(nameof(AllDisplaysSwitch));
        RebuildDisplayRows();
    }

    /// <summary>The tablet's size, read live: it can arrive after this page was created (tablet detected
    /// later). The construction-time snapshot is the fallback.</summary>
    private (float Width, float Height)? CurrentDigitizer() =>
        _deviceData?.GetTabletDigitizer(_profile.Tablet ?? "") ?? _tabletDigitizer;

    /// <summary>All displays is the remembered choice but the tablet area hasn't been fitted to the tablet's
    /// real size (chosen before the tablet was detected): fit it now. Build F, review item 1.</summary>
    private bool AllDisplaysNeedsRefit() =>
        AllDisplaysChosen && _applyAction != null && _settings != null && Displays.Count > 0
        && DisplayMappingApplier.NeedsAllDisplaysFit(_profile, CurrentDigitizer(), Displays, ForceProportions);

    /// <summary>The stored display-output rectangle (0-based desktop coords) the screen-mapping diagram
    /// overlays so an off-screen/custom mapping is shown, not just described. Null when there's no
    /// Absolute area to map. Recomputed by <see cref="RefreshTabletArea"/>.</summary>
    [ObservableProperty] private MappedOutputArea? _mappedOutput;
    public string MappingValidityText => MappingValidity switch
    {
        DisplayMappingValidity.OffScreen =>
            "This tablet's mapped area extends beyond your displays: part of the tablet maps to off-screen " +
            "space, so the pen reaches dead zones there. Pick a display below to fix it.",
        DisplayMappingValidity.Custom =>
            "This tablet isn't mapped to a single whole display (a custom or multi-display area). Pick a " +
            "display below for a standard, undistorted 1:1 setup.",
        _ => "",
    };

    // Set while the selection is moved programmatically (initial load, an adopted external change, a
    // display hot-plug) so it isn't mistaken for a user pick and auto-applied.
    private bool _suppressMappingApply;

    // Serialize + coalesce display-pick applies (#607): ApplyDisplayAsync mutates the shared profile before
    // awaiting the daemon RPC, so unawaited fast re-picks could complete out of order and leave the mapping
    // diverging from the last click. "Latest wins" — the in-flight apply finishes, then only the most
    // recently picked display is applied.
    private readonly LatestOnlyGate _mappingApplyGate = new();

    partial void OnSelectedDisplayNumberChanged(int? value)
    {
        // Picking a display applies immediately — consistent with every other edit on this tab, so there's
        // no separate Apply step. No-op when it's already the mapped display, so re-selecting the current
        // monitor doesn't needlessly re-fit the active area.
        if (_suppressMappingApply || _applyAction == null || value == null || value == CurrentlyMappedNumber())
            return;
        _ = _mappingApplyGate.RunAsync(ApplyDisplayAsync);
    }

    partial void OnIsAbsoluteOutputModeChanged(bool value)
    {
        OnPropertyChanged(nameof(IsAbsoluteMode)); // keep the Absolute/Relative toggle in sync
        OnPropertyChanged(nameof(SelectedMovement));
        OnPropertyChanged(nameof(CanCalibrate));   // calibration needs an Absolute mode (#127)
        OnPropertyChanged(nameof(CanRunCalibration));
        OnPropertyChanged(nameof(ShowConnectToCalibrateHint));
        if (!_skipOutputModeChange && value)
            _ = SetOutputMode(ModePath(true, DisableWindowsInk));
    }

    // --- Pointer calibration entry point (#127) ---

    /// <summary>Calibration corrects an Absolute mapping, so the calibration UI is only shown in an
    /// Absolute mode. (Whether it can actually run also needs a live tablet — see
    /// <see cref="CanRunCalibration"/>.)</summary>
    public bool CanCalibrate => IsAbsoluteOutputMode;

    /// <summary>Calibration captures live pen taps, so it additionally needs the tablet connected
    /// (#177) and a host that can open the overlay. Gates the Calibrate button so it can't be clicked
    /// into the "not detected" dead-end, and flips live as the tablet is (un)plugged.</summary>
    public bool CanRunCalibration => CanCalibrate && IsTabletDetected && _onCalibrate != null;

    /// <summary>In an Absolute mode but the tablet isn't connected, so calibration is shown but
    /// disabled — prompt the user to connect it (#177).</summary>
    public bool ShowConnectToCalibrateHint => CanCalibrate && !IsTabletDetected;

    /// <summary>Which display the calibration overlay opens on — the tablet's currently-mapped display —
    /// so the user knows which screen to watch. Recomputed whenever the mapping/displays change (via
    /// <see cref="RefreshTabletArea"/>).</summary>
    /// <summary>V32 (Digital Groceries' test, 1 Dec 2026; Daniel, GitHub #126): calibration is for pen displays. A tablet without a
    /// screen (Intuos, Bamboo ...) never needs it, and the page says so.</summary>
    public bool CalibrationNotNeeded => Domain.TabletKinds.IsScreenless(_profile.Tablet);
    public const string CalibrationNotNeededText =
        "Calibration is for pen displays, where you draw on the screen itself. With the {tablet} the pointer always follows the pen, so it doesn't need calibrating.";
    /// <summary>The note with the tablet's own name (Digital Groceries, 1 Dec 2026: "No it doesnt mention the name of the tablet").</summary>
    public string CalibrationNotNeededNote => CalibrationNotNeededText.Replace("{tablet}", _profile.Tablet ?? "tablet");

    /// <summary>V32: what calibration needs, said where the user is (also the message when Calibrate is clicked anyway).</summary>
    public const string CalibrationOneScreenText =
        "Calibration works on one screen. On Tablet › Pen › Mapping, map this tablet to one display, then calibrate.";

    public string CalibrationDisplayText
    {
        get
        {
            // Reads under the state line, so it says which display this calibration BELONGS to once one
            // exists, and where the overlay will appear when one doesn't. "Calibration opens on: …" was
            // right beneath a Start button and wrong beneath "Calibrated · 9 points" (#cal-state-first).
            var mapped = DisplayMappingApplier.CurrentlyMapped(_profile, Displays);
            // V32 (Digital Groceries' test, 1 Dec 2026: calibration refused with "Couldn't match ... Re-apply the display mapping"
            // after a Reset left the tablet mapped across all his screens; "I am lost"): calibration works on ONE whole screen,
            // so when the tablet is mapped to several (or part of one) the line says so, and where to change it.
            if (mapped == null && !HasCalibration) return CalibrationOneScreenText;
            var where = mapped != null ? $"Display {mapped.Number} ({mapped.Name})" : "your tablet's mapped display";
            return HasCalibration ? $"For {where}" : $"The calibration screen opens on {where}";
        }
    }

    /// <summary>Calibration capture presets: the corner method (→ homography, #195) or a finer grid
    /// (→ bilinear offsets, #196). Each backs a calibration card whose START button begins that mode.</summary>
    public IReadOnlyList<CalibrationModeChoice> CalibrationModeChoices { get; } = new List<CalibrationModeChoice>
    {
        new("4 point", CalibrationMode.Corners, 0, 0),
        new("9 point", CalibrationMode.Grid, 3, 3),
        new("25 point", CalibrationMode.Grid, 5, 5),
    };

    // Point count of the calibration currently applied to this profile (0 = none), so each card can show
    // whether it's the one in use.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCurrent4Point))]
    [NotifyPropertyChangedFor(nameof(IsCurrent9Point))]
    [NotifyPropertyChangedFor(nameof(IsCurrent25Point))]
    private int _currentCalibrationPoints;

    public bool IsCurrent4Point => CurrentCalibrationPoints == 4;
    public bool IsCurrent9Point => CurrentCalibrationPoints == 9;
    public bool IsCurrent25Point => CurrentCalibrationPoints == 25;

    // ── The calibration tab's state line and its named action (#cal-state-first) ──────────────────────
    //
    // The tab used to open with a choice — three equal cards, three equal START buttons — and left "am I
    // calibrated?" to a status line beside them. It now opens with the answer, and the action names what
    // it will do. These properties are that reading of the same underlying state.

    /// <summary>Point count of the calibration STORED on this profile, whether or not its correction is
    /// currently applied. Distinct from <see cref="CurrentCalibrationPoints"/>, which reports 0 while the
    /// correction is off because it drives the "in use" marks — but the state line has to keep saying
    /// "9 points" while you have them turned off to compare.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CalibrationStateHeadline))]
    [NotifyPropertyChangedFor(nameof(CalibrationPrimaryText))]
    [NotifyPropertyChangedFor(nameof(CalibrationPrimaryChoice))]
    private int _storedCalibrationPoints;

    /// <summary>The first thing on the tab: whether this tablet is calibrated, in plain words. "Not
    /// calibrated" is a statement of fact, not a problem — most tablets never need it — so it is worded
    /// and styled like every other state here rather than as a warning.</summary>
    public string CalibrationStateHeadline =>
        StoredCalibrationPoints <= 0 ? "Not calibrated"
        : CalibrationEnabled ? $"Calibrated · {StoredCalibrationPoints} points"
        : $"Correction off · {StoredCalibrationPoints} points";

    /// <summary>Turn the stored correction off (or back on) without losing it — the comparison you make
    /// to judge whether a calibration actually helped.</summary>
    public string CalibrationToggleText => CalibrationEnabled ? "Turn off" : "Turn on";

    /// <summary>What the primary button will do, spelled out. A bare "Recalibrate" leaves you guessing
    /// which of the three it runs; this always names the density.</summary>
    public string CalibrationPrimaryText =>
        StoredCalibrationPoints > 0
            ? $"REPEAT {StoredCalibrationPoints}-POINT CALIBRATION"
            : "CALIBRATE · 4 POINTS";

    /// <summary>The mode the primary button runs: the one you already have, or 4-point for a first
    /// calibration — the density the copy has always recommended starting from.</summary>
    public CalibrationModeChoice CalibrationPrimaryChoice =>
        CalibrationModeChoices.FirstOrDefault(c => c.Points == StoredCalibrationPoints)
        ?? CalibrationModeChoices[0];

    /// <summary>The recorded taps that carry a pixel-equivalent, for the error map. Empty for a legacy
    /// capture, which has no measured position to draw against its target.</summary>
    [ObservableProperty] private IReadOnlyList<CalibrationReportPoint> _calibrationErrorPoints = [];

    /// <summary>There are points to draw — gates the whole map block.</summary>
    [ObservableProperty] private bool _hasCalibrationErrorMap;

    /// <summary>The map's caption: typical and worst, never one figure on its own.</summary>
    [ObservableProperty] private string _calibrationErrorSummary = "";

    /// <summary>Flip the stored correction on or off. Was a two-way-bound ToggleSwitch; it is a button
    /// now so the state line can say what pressing it does ("Turn off" / "Turn on") rather than leaving
    /// you to read a switch position. The setter on <see cref="CalibrationEnabled"/> still does the work
    /// of rewriting the stored calibration with the new flag.</summary>
    [RelayCommand]
    private void ToggleCalibrationEnabled() => CalibrationEnabled = !CalibrationEnabled;

    /// <summary>Start calibrating in the chosen mode — each calibration card's START button passes its
    /// <see cref="CalibrationModeChoice"/>. Reloads afterward so the status + stale hint stay coherent (#147).</summary>
    [RelayCommand]
    private async Task StartCalibration(CalibrationModeChoice? choice)
    {
        if (_onCalibrate == null || choice == null) return;
        await _onCalibrate(choice.ToOptions());
        await Refresh();
    }

    /// <summary>True when a calibration exists but was captured against a different area mapping than
    /// the current one — it may no longer be accurate, so suggest recalibrating (#147).</summary>
    [ObservableProperty] private bool _calibrationStale;

    /// <summary>A calibration is <em>stored</em> on this profile (enabled or not) — gates the enable
    /// toggle, the Clear button, and the report card.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CalibrationDisplayText))]
    private bool _hasCalibration;

    /// <summary>Whether the stored calibration is currently applying its correction. Two-way bound to the
    /// enable toggle so it can be turned off to compare with/without the calibration, without clearing or
    /// recapturing it. Setting it from the UI rewrites the stored calibration with the new Enabled state.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CalibrationStateHeadline))]
    [NotifyPropertyChangedFor(nameof(CalibrationToggleText))]
    private bool _calibrationEnabled;

    /// <summary>Human-readable calibration state ("Not calibrated" / "Calibrated — …" / "Calibration off — …").</summary>
    [ObservableProperty] private string _calibrationStatusText = "Not calibrated";

    // Guards RefreshCalibrationStatus's assignment of CalibrationEnabled so reloading state doesn't
    // re-trigger a write.
    private bool _refreshingCalibration;

    public bool CanClearCalibration => HasCalibration && _applyAction != null;
    partial void OnHasCalibrationChanged(bool value) => OnPropertyChanged(nameof(CanClearCalibration));

    partial void OnCalibrationEnabledChanged(bool value)
    {
        if (_refreshingCalibration) return;
        _ = SetCalibrationEnabledAsync(value);
    }

    // Rewrite the stored calibration with the new enabled state, preserving its model/payload/report.
    private async Task SetCalibrationEnabledAsync(bool enabled)
    {
        var cal = CalibrationProfile.ReadProfile(_profile);
        if (cal == null) return;
        await ApplySettingsChange(p => CalibrationProfile.Write(_settings, p.Tablet ?? "", cal with { Enabled = enabled }));
    }

    // Positional report of the recorded points from the current calibration (#460). Shown as a card on
    // the Calibration tab whenever a calibration with stored points is active.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanExportCalibration))]
    private bool _hasCalibrationReport;
    [ObservableProperty] private string _calibrationReportSummary = "";
    // Fit quality derived from the recorded taps (#461): the pre-calibration pointing error, and a
    // warning when one tap looks like a misfire.
    [ObservableProperty] private bool _hasCalibrationFit;
    [ObservableProperty] private string _calibrationFitText = "";
    [ObservableProperty] private bool _hasCalibrationFitWarning;
    [ObservableProperty] private string _calibrationFitWarning = "";
    // Average pen tilt across the taps (#481) — surfaced so the natural drawing angle is visible.
    [ObservableProperty] private bool _hasCalibrationTilt;
    [ObservableProperty] private string _calibrationTiltText = "";
    public ObservableCollection<CalibrationReportRow> CalibrationReportRows { get; } = new();

    private void RefreshCalibrationStatus()
    {
        _refreshingCalibration = true;
        try
        {
            var cal = CalibrationProfile.ReadProfile(_profile);
            HasCalibration = cal != null;
            CalibrationStale = CalibrationProfile.IsStale(cal, CurrentMappingFingerprint());
            CalibrationEnabled = cal is { Enabled: true };

            static string ModeLabel(CalibrationProfile.CalibrationData c) => c.Model switch
            {
                CalibrationProfile.CalibrationModel.Homography => "4 point (perspective)", // older stores
                CalibrationProfile.CalibrationModel.Grid => $"{(c.Grid?.Cols ?? 0) * (c.Grid?.Rows ?? 0)} point",
                _ => "4 point", // least-squares affine — the current 4-point model (#483)
            };
            CalibrationStatusText = cal == null ? "Not calibrated"
                : CalibrationEnabled ? $"Calibrated — {ModeLabel(cal)}"
                : $"Calibration off — {ModeLabel(cal)}";

            // "In use" badges reflect the active correction, so nothing is "in use" while it's off.
            CurrentCalibrationPoints = !CalibrationEnabled || cal == null ? 0 : PointsOf(cal);
            // The state line and the named action describe what is STORED, which survives turning the
            // correction off — that is the whole point of being able to turn it off.
            StoredCalibrationPoints = cal == null ? 0 : PointsOf(cal);

            static int PointsOf(CalibrationProfile.CalibrationData c) => c.Model switch
            {
                CalibrationProfile.CalibrationModel.Homography => 4,
                CalibrationProfile.CalibrationModel.Grid => (c.Grid?.Cols ?? 0) * (c.Grid?.Rows ?? 0),
                _ => 4,
            };
            // The report describes the stored capture — show it whether the correction is on or off.
            UpdateCalibrationReport(cal?.Report);
        }
        finally { _refreshingCalibration = false; }
    }

    // Rebuild the report rows from the calibration's stored points (#460), or clear them if none.
    private void UpdateCalibrationReport(CalibrationReport? report)
    {
        CalibrationReportRows.Clear();
        CalibrationFitText = "";
        CalibrationFitWarning = "";
        HasCalibrationFit = false;
        HasCalibrationFitWarning = false;
        CalibrationTiltText = "";
        HasCalibrationTilt = false;
        CalibrationErrorPoints = System.Array.Empty<CalibrationReportPoint>();
        HasCalibrationErrorMap = false;
        CalibrationErrorSummary = "";
        if (report is null || report.Points.Count == 0)
        {
            HasCalibrationReport = false;
            CalibrationReportSummary = "";
            return;
        }

        // The map draws target -> measured per point, so it needs the points that recorded a
        // pixel-equivalent; legacy captures stored NaN there and simply have no map.
        var mappable = report.Points.Where(p => !float.IsNaN(p.MeasuredX) && !float.IsNaN(p.MeasuredY)).ToList();
        CalibrationErrorPoints = mappable;
        HasCalibrationErrorMap = mappable.Count > 0;
        for (int i = 0; i < report.Points.Count; i++)
        {
            var p = report.Points[i];
            bool hasPx = !float.IsNaN(p.MeasuredX) && !float.IsNaN(p.MeasuredY);
            // Δ is the signed per-axis offset (measured − target) so its direction is visible, e.g. "-7, 3".
            string delta = hasPx
                ? $"{(int)MathF.Round(p.MeasuredX - p.TargetX)}, {(int)MathF.Round(p.MeasuredY - p.TargetY)}"
                : "—";
            CalibrationReportRows.Add(new CalibrationReportRow(
                (i + 1).ToString(),
                $"{p.TargetX:0}×{p.TargetY:0}",
                hasPx ? $"{p.MeasuredX:0}×{p.MeasuredY:0}" : "—",
                delta,
                $"{p.RawX:0}, {p.RawY:0}",
                p.Samples.ToString()));
        }
        CalibrationReportSummary = $"{report.DisplayName} · captured {report.CapturedAt}";
        HasCalibrationReport = true;

        // Fit quality: the pre-calibration pointing error the taps recorded (#461). A single outlier tap
        // is flagged as a likely misfire — the practical "this capture looks off" signal.
        if (report.ComputeFit() is { } fit)
        {
            CalibrationFitText = $"Pointing error corrected: {fit.RmsErrorPx:0} px RMS · up to {fit.MaxErrorPx:0} px";
            // The map's caption, deliberately in the plural. A single average is the thing the map exists
            // to replace — the drift usually grows toward one corner, and "typical" alone hides that.
            CalibrationErrorSummary = $"Typical {fit.RmsErrorPx:0} px · worst {fit.MaxErrorPx:0} px";
            HasCalibrationFit = true;
            if (fit.HasOutlier && fit.OutlierIndex < report.Points.Count)
            {
                CalibrationFitWarning =
                    $"Point {fit.OutlierIndex + 1} stands out ({report.Points[fit.OutlierIndex].ErrorPx:0} px) — " +
                    "that tap may have missed the target; consider redoing the calibration.";
                HasCalibrationFitWarning = true;
            }
        }

        // Natural pen tilt across the taps (#481). Absent when the tablet doesn't report tilt.
        if (report.ComputeTilt() is { } tilt)
        {
            CalibrationTiltText =
                $"Pen tilt while calibrating: {tilt.AltitudeDeg:0}° from the surface, leaning {Compass(tilt.AzimuthDeg)}.";
            HasCalibrationTilt = true;
        }
    }

    // Azimuth (0° = +X / right, increasing toward +Y / down) → a rough compass word for the readout.
    private static string Compass(float azimuthDeg)
    {
        string[] dirs = { "right", "down-right", "down", "down-left", "left", "up-left", "up", "up-right" };
        int idx = (int)MathF.Round(azimuthDeg / 45f) & 7;
        return dirs[idx];
    }

    /// <summary>Copy the calibration report as tab-separated text for sharing / debugging (#460).</summary>
    [RelayCommand]
    private void CopyCalibrationReport()
    {
        if (!HasCalibrationReport) return;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Calibration report — {CalibrationReportSummary}");
        sb.AppendLine("#\tTarget (px)\tMeasured (px)\tΔ (px)\tMeasured raw (tablet)\tSamples");
        foreach (var r in CalibrationReportRows)
            sb.Append(r.Index).Append('\t').Append(r.Target).Append('\t').Append(r.Measured).Append('\t')
              .Append(r.Delta).Append('\t').Append(r.Raw).Append('\t').Append(r.Samples).Append('\n');
        if (HasCalibrationFit) sb.Append('\n').AppendLine(CalibrationFitText);
        if (HasCalibrationFitWarning) sb.AppendLine(CalibrationFitWarning);
        if (HasCalibrationTilt) sb.AppendLine(CalibrationTiltText);
        if (ClipboardText.TrySet(sb.ToString()))
            ActionConfirmation.Show("confirm.report_copied", "Report copied");
    }

    /// <summary>Remove the calibration filter, returning the pointer to its uncorrected default.</summary>
    [RelayCommand]
    private async Task ClearCalibration()
    {
        if (await ApplySettingsChange(p => CalibrationProfile.Clear(_settings, p.Tablet ?? "")))
            ActionConfirmation.Show("confirm.calibration_cleared", "Calibration cleared");
    }

    /// <summary>Fingerprint of the profile's current Absolute mapping (input + output area + mapped
    /// display), matching how <see cref="CalibrationProfile.Fingerprint"/> was written at calibration.</summary>
    private string? CurrentMappingFingerprint()
    {
        var abs = _profile.AbsoluteModeSettings;
        if (abs?.Tablet is not { } t || abs.Display is not { } d || CurrentlyMappedNumber() is not { } num)
            return null;
        var input = new MappingArea(t.X, t.Y, t.Width, t.Height, t.Rotation);
        var output = new MappingArea(d.X, d.Y, d.Width, d.Height);
        return CalibrationProfile.Fingerprint(input, output, num);
    }

    // ---- Calibration import / export (#545, moved from the Developer page). Save this tablet's
    // calibration (recorded taps + solved model) to a portable JSON, then restore it later without
    // re-tapping. Import is matching-only: it applies only when this tablet's current mapping matches the
    // captured one. The file picker itself lives in the view (it needs the window's StorageProvider). ----

    /// <summary>Status/summary line for the last calibration import/export.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCaptureStatus))]
    private string _captureStatus = "";

    public bool HasCaptureStatus => !string.IsNullOrEmpty(CaptureStatus);

    /// <summary>Export is only offered when there's a calibration with recorded taps to save.</summary>
    public bool CanExportCalibration => HasCalibrationReport;

    /// <summary>A default file name for the export dialog: <c>calibration-{N}point-{tablet}-{stamp}.json</c>.</summary>
    public string SuggestedCaptureFileName
    {
        get
        {
            var cal = CalibrationProfile.ReadProfile(_profile);
            var count = cal?.Report is { Points.Count: > 0 } r ? $"{r.Points.Count}point-" : "";
            return $"calibration-{count}{Sanitize(TabletName)}-{DateTime.Now:yyyyMMdd-HHmmss}.json";
        }
    }

    /// <summary>Build the export JSON for this tablet's saved calibration, or null (with a status set) when
    /// there's nothing to export. The view writes the returned text to the chosen file.</summary>
    public string? BuildCaptureJson()
    {
        if (!TryCalibrationContext(out var ctx, out var error)) { CaptureStatus = error; return null; }
        var cal = CalibrationProfile.ReadProfile(_profile);
        if (cal == null)
        { CaptureStatus = $"{TabletName} has no calibration to export — calibrate it first."; return null; }
        if (cal.Report == null || cal.Report.Points.Count == 0)
        { CaptureStatus = $"{TabletName}'s calibration has no recorded taps to export (it predates point capture)."; return null; }
        return CalibrationCaptureService.Build(TabletName, ctx.Digi, ctx.Input, ctx.Output, ctx.Display, cal).ToJson();
    }

    public void NoteCaptureExported(string path)
    {
        CaptureStatus = $"Exported calibration to {path}.";
        ActionConfirmation.Show("confirm.calibration_exported", "Calibration exported");
    }

    /// <summary>Import a previously exported calibration and apply it to this tablet. Matching-only — it
    /// applies only when the tablet's current mapping matches the capture; otherwise it explains why.</summary>
    public async Task ImportCalibrationAsync(string json, string fileName)
    {
        var capture = CalibrationCapture.FromJson(json);
        if (capture == null)
        { CaptureStatus = "Couldn't read that file as a calibration (invalid JSON)."; return; }
        if (capture.SchemaVersion > CalibrationCapture.CurrentSchemaVersion)
        { CaptureStatus = $"That file is newer (v{capture.SchemaVersion}) than this app supports (v{CalibrationCapture.CurrentSchemaVersion}). Update the app."; return; }
        if (capture.Points.Count == 0)
        { CaptureStatus = "That file has no recorded calibration taps."; return; }

        if (!TryCalibrationContext(out var ctx, out var error)) { CaptureStatus = error; return; }
        if (!CalibrationCaptureService.Matches(capture, ctx.Digi, ctx.Input, ctx.Output, ctx.Display.Number, out var reason))
        {
            CaptureStatus = $"This calibration doesn't match {TabletName}'s current setup ({reason}). " +
                            "Import is matching only. Map the tablet to the captured area, or recalibrate.";
            return;
        }

        var fingerprint = CalibrationProfile.Fingerprint(ctx.Input, ctx.Output, ctx.Display.Number);
        var data = CalibrationCaptureService.ToCalibrationData(capture, fingerprint);
        if (data == null)
        { CaptureStatus = "That file has no solved calibration model to apply."; return; }

        var applied = await ApplySettingsChange(p => CalibrationProfile.Write(_settings, p.Tablet ?? "", data));
        CaptureStatus = $"Imported {fileName} and applied it to {TabletName}.";
        if (applied) ActionConfirmation.Show("confirm.calibration_imported", "Calibration imported");
    }

    // This tablet's calibration mapping context (digitizer + input/output areas + the mapped display),
    // resolved from its current Absolute mapping — what Build/Matches need.
    private bool TryCalibrationContext(
        out (TabletDigitizerSpec Digi, MappingArea Input, MappingArea Output, DisplayInfo Display) ctx, out string error)
    {
        ctx = default;
        var abs = _profile.AbsoluteModeSettings;
        if (abs?.Tablet is not { } t || abs.Display is not { } disp
            || t.Width <= 0 || t.Height <= 0 || disp.Width <= 0 || disp.Height <= 0)
        { error = $"{TabletName} needs an Absolute mapping with a known area + display first."; return false; }

        if (_deviceData?.GetDigitizerSpec(_profile.Tablet ?? "") is not { } digi)
        { error = $"Couldn't read {TabletName}'s digitizer spec."; return false; }

        if (DisplayMappingApplier.CurrentlyMapped(_profile, Displays) is not { } display)
        { error = "Couldn't match the mapped area to a connected display."; return false; }

        var input = new MappingArea(t.X, t.Y, t.Width, t.Height, t.Rotation);
        var output = new MappingArea(disp.X, disp.Y, disp.Width, disp.Height);
        ctx = (digi, input, output, display);
        error = "";
        return true;
    }

    private static string Sanitize(string s)
    {
        foreach (var c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '-');
        return s.Replace(' ', '-');
    }

    partial void OnIsRelativeOutputModeChanged(bool value)
    {
        if (!_skipOutputModeChange && value)
            _ = SetOutputMode(ModePath(false, DisableWindowsInk));
    }

    /// <summary>True when the profile is on an Absolute output mode (Windows Ink absolute on Windows, OTD's
    /// native absolute elsewhere) — drives the Movement cards' checked state (read-only / one-way). The mode
    /// is CHANGED via <see cref="SelectMovementCommand"/>, not by writing this: two RadioButtons in a group
    /// both TwoWay-bound here (one inverted) fought each other into an infinite apply↔reload loop, so
    /// selection is now command-driven and the checked state is display-only.</summary>
    public bool IsAbsoluteMode => IsAbsoluteOutputMode;

    /// <summary>One entry in a rich dropdown on the pen page: a short title plus the line that explains it.
    /// <see cref="Key"/> is the argument the matching Select… command takes.</summary>
    public sealed record ChoiceOption(string Key, string Title, string Description);

    /// <summary>V29 #198: built again after a language change (it was built once, so the Movement box kept the old language
    /// until a restart).</summary>
    public ChoiceOption[] MovementOptions => _movementOptions ??=
    [
        new("absolute", Localizer.Te("tablet.pen.movement_absolute", "Normal (Absolute)"),
            Localizer.Te("tablet.pen.movement_absolute_help", "The pen maps 1:1 to the screen.")),
        new("relative", Localizer.Te("tablet.pen.movement_relative", "Relative (slow / no mouse-like speed-up)"),
            Localizer.Te("tablet.pen.movement_relative_help", "The pointer moves from where it is, by how far the pen moves. No Mac-style speed-up.")),
    ];
    private ChoiceOption[]? _movementOptions;

    public ChoiceOption[] PressModeOptions { get; } =
    [
        new("pen", "Presses normally", "Works like an artist would expect, with pressure sensitivity and tilt"),
        new("mouse", "Presses like a mouse", "No pressure sensitivity or tilt"),
    ];

    /// <summary>The Movement dropdown's selection. Derived from the profile, and the setter only forwards a
    /// real pick to <see cref="SelectMovementCommand"/> — which no-ops when the mode is already there, so
    /// the ComboBox echoing the getter back on a reload cannot start an apply↔reload loop.</summary>
    public ChoiceOption SelectedMovement
    {
        get => MovementOptions[IsAbsoluteMode ? 0 : 1];
        set
        {
            if (value == null) return;
            SelectMovementCommand.Execute(value.Key);
            OnPropertyChanged(); // snap back to the profile's mode if the change did not apply
        }
    }

    /// <summary>The Pressing dropdown's selection — same shape as <see cref="SelectedMovement"/>.</summary>
    public ChoiceOption SelectedPressMode
    {
        get => PressModeOptions[DisableWindowsInk ? 1 : 0];
        set
        {
            if (value == null) return;
            SelectPressModeCommand.Execute(value.Key);
            OnPropertyChanged();
        }
    }

    /// <summary>User picked a Movement card (Absolute / Relative). Fires only on a real click — unlike a
    /// TwoWay IsChecked binding, which the RadioButton group re-triggers on every reload.</summary>
    [RelayCommand]
    private void SelectMovement(string mode)
    {
        bool wantAbsolute = mode == "absolute";
        // Already in the requested direction? No-op. This keeps a redundant click from re-applying (the
        // save-loop guard), AND stops a tablet that's already on a *native* Absolute/Relative mode from
        // being force-swapped to the Windows-Ink equivalent on a click — the one deliberate, documented
        // Windows behaviour change from the output-mode generalisation (#140 / the #510 review). Only a
        // genuine direction change applies the platform-preferred mode.
        if (wantAbsolute ? IsAbsoluteOutputMode : IsRelativeOutputMode) return;
        // Preserve the current Windows-Ink choice when switching direction (#549).
        _ = SetOutputMode(ModePath(wantAbsolute, DisableWindowsInk));
    }

    private async Task<bool> SetOutputMode(string path)
    {
        // Never re-apply the mode we're already on (also makes a redundant card click a no-op).
        if (OutputModePath.Equals(path, StringComparison.OrdinalIgnoreCase)) return false;

        // Record the Windows-Ink opt-out BEFORE applying, not after. The apply triggers a daemon reload
        // whose WindowsInkAutoSetup re-enables Windows Ink on every detected tablet that isn't opted out
        // (Services/WindowsInkAutoSetup). If the flag is set only after the await, that reconcile races in
        // first, sees this tablet as still-not-opted-out, and flips it back to Windows Ink — so "Don't use
        // Windows Ink" would switch on for a moment then immediately revert (#winink-revert).
        if (path.Contains("WinInk", StringComparison.OrdinalIgnoreCase))
            WinInkAutoOptOut.Clear(_profile.Tablet);
        else
            WinInkAutoOptOut.OptOut(_profile.Tablet);

        return await ApplySettingsChange(p =>
        {
            p.OutputMode ??= new PluginSettingStore(path, true);
            p.OutputMode.Path = path;
        });
    }

    // ── "Don't use Windows Ink" toggle — Windows-only, applies to both movement modes (#549) ─────────
    /// <summary>Whether the "Don't use Windows Ink" toggle applies: any mode on Windows. Off-Windows there
    /// is no Windows Ink (OTD's native output is already used), so the toggle is hidden.</summary>
    public bool CanDisableWindowsInk => OperatingSystem.IsWindows();

    /// <summary>On → swap the current mode's Windows-Ink variant for OTD's plain (native) output, so the pen
    /// behaves like a mouse at the cost of pressure and tilt. Orthogonal to Absolute/Relative — it applies
    /// to whichever direction is active (#549). Reads back from the profile in
    /// <see cref="RefreshFromProfile"/> (guarded); only a real user toggle applies a mode change.</summary>
    [ObservableProperty] private bool _disableWindowsInk;

    partial void OnDisableWindowsInkChanged(bool value)
    {
        OnPropertyChanged(nameof(SelectedPressMode));
        if (_skipOutputModeChange || !OperatingSystem.IsWindows()) return;
        _ = SetOutputMode(ModePath(IsAbsoluteOutputMode, value));
    }

    /// <summary>User picked a Press mode: "pen" = Windows Ink (pressure + tilt) or "mouse" = OTD's plain
    /// output. Command-driven and display-only for the same reason as <see cref="SelectMovementCommand"/> —
    /// two grouped RadioButtons TwoWay-bound to <see cref="DisableWindowsInk"/> would fight on reload.</summary>
    [RelayCommand]
    private void SelectPressMode(string mode)
    {
        bool wantDisable = mode == "mouse";
        if (DisableWindowsInk == wantDisable) return; // no-op if already there
        DisableWindowsInk = wantDisable; // OnDisableWindowsInkChanged applies the mode change
    }

    public TabletDetailViewModel(Profile profile, Settings? settings,
        Func<Settings, Task<SettingsApplyOutcome>>? applyAction = null,
        Func<Task<(Settings? Settings, Profile? Profile)>>? refreshAction = null,
        (float Width, float Height)? tabletDigitizer = null,
        IDaemonDebugSession? penInput = null,
        Func<bool>? isDetected = null,
        IDeviceData? deviceData = null,
        Func<Task>? forgetAction = null,
        Func<CalibrationOptions, Task>? onCalibrate = null,
        Func<AuxBinding, string, Task<AuxBinding?>>? editBinding = null,
        Action? openConfigsPage = null,
        Func<Task>? restartDriver = null,
        Action? sendReport = null)
    {
        _profile = profile;
        _settings = settings;
        // The profile has to be a live reference inside the settings this editor will submit; edits go to
        // the first and are sent via the second. AdoptProfile has asserted this since #124 — the
        // constructor did not, which is how a caller pairing a profile with a different copy of the
        // settings went unnoticed until it was reviewed.
        Debug.Assert(settings == null || settings.Profiles.Contains(profile),
            "The profile must be a reference inside the settings the editor will submit.");
        _applyAction = applyAction;
        _editBinding = editBinding;
        _refreshAction = refreshAction;
        _isDetectedProbe = isDetected;
        _tabletDigitizer = tabletDigitizer;
        _deviceData = deviceData;
        _forgetAction = forgetAction;
        _onCalibrate = onCalibrate;
        _openConfigsPage = openConfigsPage;
        _restartDriver = restartDriver;
        _sendReport = sendReport;

        if (penInput != null)
        {
            _penInput = new DaemonPenInputSource(penInput, AcceptDeviceReportForThisTablet);
            _penInput.Sample += OnPenSample;
            _penInput.AuxButtons += OnAuxButtons;
            _penInput.PenButtons += OnPenButtons;
            _penInput.WheelButtons += OnWheelButtons;
            _penInput.WheelPositions += OnWheelPositions;
            _penInput.WheelDeltas += OnWheelDeltas;
            _penInput.Touches += OnTouches;
            _penInput.TouchPoints += OnTouchPoints;   // V36 item 22: the Touch tab's live finger dots
        }

        // Live-refresh the detection banner + tablet-dependent actions as tablets connect/disconnect
        // while this view is open (#177, via the session's DataLoaded after a TabletsChanged push #170).
        if (_deviceData != null)
        {
            _deviceData.DataLoaded += RefreshDetectionStatus;
            _deviceData.DataLoaded += RefreshConfigOverride;   // config dir + files arrive/change on reload (#467)
        }

        // Show/hide the developer-only Filters/JSON tabs live as their Developer-tab toggles change.
        DeveloperSettings.Instance.PropertyChanged += OnDeveloperSettingsChanged;

        TabletName = profile.Tablet ?? "Unknown Tablet";
        HasAreaMapping = profile.AbsoluteModeSettings != null;

        Displays = DisplayEnumerator.Enumerate();
        LoadAuxEnabledState();
        LoadWheelEnabledState();
        LoadAppProfiles();
        LoadPenProfiles();
        RefreshFromProfile();
        RefreshDetectionStatus();
        RefreshConfigOverride();
        // Highlight the display the tablet is currently mapped to (else the primary). Suppress auto-apply
        // for this initial, programmatic selection so opening the page doesn't re-apply the mapping.
        _suppressMappingApply = true;
        SelectedDisplayNumber = DefaultSelectedDisplay();
        _suppressMappingApply = false;
    }

    /// <summary>Show the Filters tab (under More). TASKS #17: for everyone now, so plugin filters such as
    /// Antichatter can be turned on (Kert, 8 Nov); it used to be developer-only.</summary>
    public bool ShowFiltersTab => true;
    /// <summary>Show the JSON tab — the raw settings JSON, hidden unless enabled on Advanced → Developer.</summary>
    public bool ShowJsonTab => DeveloperSettings.Instance.ShowJsonTab;
    /// <summary>Show the "Cut below input minimum" dead-zone checkbox in Pressure Dynamics — hidden unless
    /// re-enabled on the Developer tab (#569).</summary>
    public bool ShowCutBelowMinimum => DeveloperSettings.Instance.ShowCutBelowMinimum;

    private void OnDeveloperSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DeveloperSettings.ShowFiltersTab)) OnPropertyChanged(nameof(ShowFiltersTab));
        else if (e.PropertyName == nameof(DeveloperSettings.ShowJsonTab)) OnPropertyChanged(nameof(ShowJsonTab));
        else if (e.PropertyName == nameof(DeveloperSettings.ShowCutBelowMinimum)) OnPropertyChanged(nameof(ShowCutBelowMinimum));
    }

    // Parameterless constructor for design-time
    public TabletDetailViewModel()
    {
        _profile = new Profile { Tablet = "Design Tablet", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        TabletName = "Design Tablet";
        Displays = [];
    }

    private static string? GetPluginFriendlyName(string? path) =>
        path == null ? null : AppInfo.PluginManager.GetFriendlyName(path);

    private static string GetBindingName(PluginSettingStore? store) =>
        PenSwitchBinding.GetBindingLabel(store, GetPluginFriendlyName);

    /// <summary>Set when an in-page Refresh finds this tablet's profile gone (unplugged/removed since
    /// it was opened); surfaced as a header warning. Cleared on a successful refresh.
    /// (#124 / Cursor review on #125)</summary>
    [ObservableProperty] private string? _refreshWarning;

    // --- Tablet detected/connected banner (#132) ---

    /// <summary>True when this tablet is the currently-connected one (green check vs. amber warning).</summary>
    [ObservableProperty] private bool _isTabletDetected;
    /// <summary>Short detection status for the header chip ("Detected" / "Not detected").</summary>
    [ObservableProperty] private string _detectionText = "";
    /// <summary>Longer detail shown under the header when the tablet isn't detected (empty when it is).</summary>
    [ObservableProperty] private string _detectionDetail = "";

    /// <summary>Whether this view draws its own header (name + status chip + Refresh/Forget). The TABLET
    /// page host (#542) sets this false because it owns the switcher-dropdown header and mirrors the
    /// status/actions there; standalone uses (e.g. the focused Pen Dynamics dialog) keep it true.</summary>
    [ObservableProperty] private bool _showHeader = true;

    partial void OnIsTabletDetectedChanged(bool value)
    {
        // Tablet-dependent actions follow the live detection state (#177).
        OnPropertyChanged(nameof(CanRunCalibration));
        OnPropertyChanged(nameof(ShowConnectToCalibrateHint));
    }

    /// <summary>Re-evaluate the detection banner + tablet-dependent actions from the current session
    /// state. Called on open, on manual Refresh, and live whenever the daemon reports a tablet
    /// add/remove while the page stays open (#177, driven by the #170 TabletsChanged signal).</summary>
    public void RefreshDetectionStatus()
    {
        IsTabletDetected = _isDetectedProbe?.Invoke() ?? false;
        DetectionText = IsTabletDetected ? "Detected" : "Not detected";
        DetectionDetail = IsTabletDetected ? "" : Localizer.Te("tablet.not_detected.detail", "Not detected. Showing this tablet's saved settings.");
        OnPropertyChanged(nameof(ShowNotDetectedHelp));
        // Detection changing is exactly when the digitizer specs (dis)appear, so recompute the active
        // area too. This self-heals "Active-area details aren't available" on reconnect — no restart.
        RefreshTabletArea();
        RefreshAbout(); // the ABOUT facts come from the same specs, so recover them on reconnect too
        // Version 16: whether the wheels are touch strips also comes from the specs; relabel once they arrive.
        bool strips = _deviceData != null && TabletAboutInfo.From(_deviceData.TabletsWithRemembered, TabletName)?.WheelsAreTouchStrips == true;
        if (Wheels.Count > 0 && Wheels[0].IsStrip != strips) RefreshWheels();
        // The tablet's size may only now be known: finish an All displays choice made before detection.
        MaybeRefitAllDisplays();
    }

    // ---- #27 + #30 (Mike Milo, Wacom comparison point 6): when the tablet isn't found, say what to try ----------
    private readonly Func<Task>? _restartDriver;
    private readonly Action? _sendReport;

    /// <summary>Not found, and there is something to offer (restart the driver, send a report) instead of a dead end.</summary>
    public bool ShowNotDetectedHelp => !IsTabletDetected && (_restartDriver != null || _sendReport != null);
    public bool CanRestartDriverHere => _restartDriver != null;
    public bool CanSendReportHere => _sendReport != null;

    public string NotDetectedHelp => Localizer.Te("tablet.not_detected.help",
        "If it is plugged in: check it has power and that its USB cable goes straight into the Mac, not through a hub. Then click Restart driver. Still not found? Send a report and we will look into it.");

    public string RestartDriverLabel => Localizer.Te("settings.troubleshoot.restart_button", "Restart driver");
    public string SendReportLabel => Localizer.Te("tablet.not_detected.report", "Send a report…");

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private async Task RestartDriverHere()
    {
        if (_restartDriver == null) return;
        try { await _restartDriver(); }
        catch (Exception ex) { AppLog.Warn("Restart driver from the tablet page failed.", ex); }
        RefreshDetectionStatus();
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void SendReportHere() => _sendReport?.Invoke();

    // The last (tablet size, desktop, rotation) a refit was attempted for, so a daemon that stores the area
    // slightly differently can't make every settings refresh re-apply it again (no apply loop).
    private string? _allDisplaysRefitTried;

    private void MaybeRefitAllDisplays()
    {
        if (!AllDisplaysNeedsRefit()) return;
        var key = $"{CurrentDigitizer()}|{DisplayMappingApplier.AllDisplaysArea(Displays)}|{_profile.AbsoluteModeSettings?.Tablet?.Rotation}|{ForceProportions}";
        if (key == _allDisplaysRefitTried) return;
        _allDisplaysRefitTried = key;
        AutoRefitAllDisplays();
    }

    /// <summary>Version 25: a re-fit the app makes on its own because All displays is the remembered choice
    /// (page open, tablet detected, display change). The session applies AND saves it, so opening this page
    /// never leaves "Unsaved changes"; the page picks the result up when the settings reload. Without a
    /// session (tests/previews) it falls back to the page's own apply.</summary>
    private void AutoRefitAllDisplays()
    {
        if (_deviceData is Services.AppSession session) { _ = session.RefitRememberedAllDisplaysAsync(Displays); return; }
        _ = MapAllDisplays();
    }

    /// <summary>Rebuild the ABOUT tab's fact lists from the tablet's live specs (empty when not detected).</summary>
    private void RefreshAbout()
    {
        TabletAboutInfo? info = null;
        // GitHub #119: a fault in reading the specs crashed the app here (nothing caught it). Now the page shows no
        // facts and the reason goes in the app log, so a report shows it.
        try { info = _deviceData != null ? TabletAboutInfo.From(_deviceData.TabletsWithRemembered, TabletName) : null; }
        catch (Exception ex) { AppLog.Warn($"Couldn't read the tablet facts for \"{TabletName}\"; the About page stays empty.", ex); }
        TabletFacts = info != null ? TabletAboutFacts.BuildFacts(info) : System.Array.Empty<TabletFact>();
        ActiveAreaFacts = info != null ? TabletAboutFacts.BuildActiveAreaFacts(info) : System.Array.Empty<TabletFact>();
        TabletFeatures = info != null ? TabletAboutFacts.BuildFeatures(info, TouchTrackpadEnabled) : System.Array.Empty<TabletFact>();
        SetAboutDiagram(info);
    }

    /// <summary>Version 9 leftovers: rebuild localised ABOUT fact labels and pen-button test line after a language change.</summary>
    public void RefreshLocalizedLabels()
    {
        _movementOptions = null;                       // V29 #198: the Movement box follows the language at once
        OnPropertyChanged(nameof(MovementOptions));
        OnPropertyChanged(nameof(SelectedMovement));
        RefreshAbout();
        OnPropertyChanged(nameof(PenButtonTestText));
        OnPropertyChanged(nameof(PenButtonTestAllTexts));
        OnPropertyChanged(nameof(WheelEnableLabel));
        OnPropertyChanged(nameof(WheelsTabLabel));
        OnPropertyChanged(nameof(WheelAboutEnableText));
        OnPropertyChanged(nameof(WheelAboutTitle));
        OnPropertyChanged(nameof(WheelAboutTurnsText));
        OnPropertyChanged(nameof(WheelAboutCheckText));
        RefreshRadialSpot();   // TASKS #63: the radial picture's texts follow the language
        foreach (var n in new[] { nameof(TouchSpeedLabel), nameof(TouchSpeedHint), nameof(ScrollMomentumLabel), nameof(ScrollMomentumHint) })
            OnPropertyChanged(n);
    }

    // ── ABOUT tab's active-area diagram ─────────────────────────────────────────────────────────────
    // A to-scale rectangle of the tablet's active area, with its width, height and diagonal called out.
    // The numbers are already in the fact list above; the point of the drawing is the SHAPE — how square
    // or how wide a tablet is reads instantly here and not at all from "224 × 148 mm".

    /// <summary>Longest edge of the drawing, in DIPs. The rectangle is scaled to fit this box on its longer
    /// side, so a wide tablet and a squarer one are drawn at comparable visual weight.</summary>
    private const double AboutDiagramMax = 232;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAboutDiagram))]
    private double _aboutDiagramWidth;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AboutDiagramDiagonal))]
    private double _aboutDiagramHeight;

    /// <summary>The corner-to-corner line, built here rather than in the view: a Geometry bound straight to
    /// Path.Data is an ordinary property binding, whereas binding a Point into a nested LineGeometry relies
    /// on a non-visual element inheriting DataContext.</summary>
    public Avalonia.Media.Geometry? AboutDiagramDiagonal => HasAboutDiagram
        ? new Avalonia.Media.LineGeometry(new Avalonia.Point(0, AboutDiagramHeight),
                                          new Avalonia.Point(AboutDiagramWidth, 0))
        : null;

    [ObservableProperty] private string _aboutDiagramWidthLabel = string.Empty;
    [ObservableProperty] private string _aboutDiagramHeightLabel = string.Empty;
    [ObservableProperty] private string _aboutDiagramDiagonalLabel = string.Empty;

    /// <summary>Only drawn when the tablet is detected and reports a sane active area.</summary>
    public bool HasAboutDiagram => AboutDiagramWidth > 0;

    private void SetAboutDiagram(TabletAboutInfo? a)
    {
        if (a is null || a.WidthMm <= 0 || a.HeightMm <= 0)
        {
            AboutDiagramWidth = 0;
            AboutDiagramHeight = 0;
            return;
        }

        // Scale on the longer edge so the rectangle always fills the box in one direction.
        double scale = AboutDiagramMax / System.Math.Max(a.WidthMm, a.HeightMm);
        AboutDiagramWidth = System.Math.Round(a.WidthMm * scale);
        AboutDiagramHeight = System.Math.Round(a.HeightMm * scale);

        double diag = System.Math.Sqrt(a.WidthMm * a.WidthMm + a.HeightMm * a.HeightMm);
        AboutDiagramWidthLabel = $"{a.WidthMm:0.#} mm";
        AboutDiagramHeightLabel = $"{a.HeightMm:0.#} mm";
        AboutDiagramDiagonalLabel = $"{diag:0.#} mm";
    }

    /// <summary>The tablet's core spec read-out for the ABOUT tab's SPECIFICATIONS card (identity + active
    /// area size / diagonal / aspect ratio). Each row is included only when known.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTabletFacts))]
    private IReadOnlyList<TabletFact> _tabletFacts = System.Array.Empty<TabletFact>();

    public bool HasTabletFacts => TabletFacts.Count > 0;

    /// <summary>The active area's measurements — size, diagonal, aspect ratio. Its own list so the ABOUT
    /// tab can group them under ACTIVE AREA with the drawing, rather than trailing the model's identity.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActiveAreaFacts))]
    private IReadOnlyList<TabletFact> _activeAreaFacts = System.Array.Empty<TabletFact>();

    public bool HasActiveAreaFacts => ActiveAreaFacts.Count > 0;

    /// <summary>The tablet's capability read-out for the ABOUT tab's FEATURES card — everything after the
    /// active-area aspect ratio (resolution, pressure, buttons, wheels/strips, touch, USB id).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTabletFeatures))]
    private IReadOnlyList<TabletFact> _tabletFeatures = System.Array.Empty<TabletFact>();

    public bool HasTabletFeatures => TabletFeatures.Count > 0;


    // --- Config-override notice (#467): mirror the Home "Needs attention" card on the ABOUT tab, so the
    // use of a custom config that shadows OTD's built-in is visible right where the tablet is inspected. ---

    /// <summary>This tablet is driven by a user config file that overrides OTD's vetted built-in of the
    /// same name — shows an attention card on the ABOUT tab (#467).</summary>
    [ObservableProperty] private bool _isConfigOverride;

    private void RefreshConfigOverride()
    {
        IsConfigOverride = _deviceData != null
            && !string.IsNullOrEmpty(TabletName)
            && TabletConfigInspector.OverriddenBaseNames(_deviceData.ConfigurationDirectory).Contains(TabletName);
    }

    /// <summary>Open the CONFIGS page to review/remove the override (the card's Review button).</summary>
    [RelayCommand]
    private void ReviewConfig() => _openConfigsPage?.Invoke();

    [RelayCommand]
    private async Task Refresh()
    {
        if (_refreshAction == null) return;
        var (settings, profile) = await _refreshAction();
        if (profile == null)
        {
            // The tablet/profile is gone (unplugged or removed since it was opened). Keep showing the
            // last-known data rather than blanking it, but warn it may be stale.
            RefreshWarning = "No longer detected. Showing the last known settings.";
            RefreshDetectionStatus();
            return;
        }

        if (settings == null) { RefreshDetectionStatus(); return; }
        if (_unsubmitted == DraftGroup.None) AdoptProfile(settings, profile);
    }

    private void AdoptProfile(Settings settings, Profile profile)
    {
        NoteDraftEdit();
        _settings = settings;
        _profile = profile;
        RefreshWarning = null;
        RefreshFromProfile();
        _suppressMappingApply = true;
        SelectedDisplayNumber = DefaultSelectedDisplay();
        _suppressMappingApply = false;
        RefreshDetectionStatus();
    }

    public void ReconcileExternalChange(Settings? settings, Profile? profile)
    {
        if (settings is null || profile is null || _unsubmitted != DraftGroup.None) return;
        if (ProfileFingerprint.Compute(profile) != ProfileFingerprint.Compute(_profile))
            AdoptProfile(settings, profile);
    }

    /// <summary>Drop pending input after explicit reload or a connection boundary.</summary>
    public void ResetPendingEdits()
    {
        NoteDraftEdit();
        _unsubmitted = DraftGroup.None;
        _persistDebounce.CancelPending();
        _hoverPersistDebounce.CancelPending();
        _touchPersistDebounce.CancelPending();
        _sizeDebounce.CancelPending();
        _wheelThresholdDebounce.CancelPending();
        _pendingThresholds.Clear();
        _sizeEditPending = false;
        RefreshFromProfile();
    }

    public bool HasPendingEdits => _unsubmitted != DraftGroup.None;

    /// <summary>Save flushes every input group before persisting the shared workspace.</summary>
    public async Task FlushPendingEditsAsync()
    {
        await _persistDebounce.FlushAsync();
        await _hoverPersistDebounce.FlushAsync();
        await _touchPersistDebounce.FlushAsync();
        await _sizeDebounce.FlushAsync();
        await _wheelThresholdDebounce.FlushAsync();
    }


    /// <summary>Copy the stashed All BindingSettings onto <see cref="_profile"/> after a live overlay
    /// was cleared, so the next submit writes All rather than the previous app's table.</summary>
    private void RestoreAllBindingsOntoProfile()
    {
        var tablet = _profile.Tablet ?? "";
        var raw = AppSettings.Get(PerAppBindingRuntime.AllBindingsKey(tablet));
        if (string.IsNullOrEmpty(raw)) return;
        try
        {
            var b = JsonConvert.DeserializeObject<BindingSettings>(raw);
            if (b != null) _profile.BindingSettings = b;
        }
        catch (Exception ex) { AppLog.Warn("Couldn't restore All bindings onto the editor profile.", ex); }
    }

    private async Task<bool> ApplySettingsChange(Action<Profile> modify)
    {
        if (_applyAction == null || _settings == null)
        {
            AppLog.Warn("Settings change refused: this page can't edit settings right now (no live driver connection for it).");
            return false;
        }
        // If a per-app or extra-pen overlay is on the daemon/workspace, restore All bindings first so this
        // edit (mapping, dynamics, All bindings) lands on the All table — not the transient overlay.
        // #74: an extra pen's overlay counts too (it was missed when only AppliedBundleId was checked).
        var overlayLive = PerAppBindingRuntime.Shared?.OverlayLive == true;
        if (overlayLive)
        {
            await PerAppBindingRuntime.Shared!.EnsureAllOnDaemonAsync();
            RestoreAllBindingsOntoProfile();
        }
        var draft = NoteDraftEdit();
        modify(_profile);
        // TASKS #15: the edit landed on All, so the All stash must hold it too. Otherwise the page (which
        // shows the stash while an overlay is live) and the next All restore bring back the old value,
        // e.g. the Double Click Fix slider jumping back to 50.
        if (overlayLive) PerAppBindingRuntime.SyncAllBindings(_profile.Tablet ?? "", _profile.BindingSettings);
        var outcome = await SubmitAsync(_settings);
        if (draft != _draftGeneration || _unsubmitted != DraftGroup.None)
        {
            AppLog.Warn($"Settings change ({outcome}) not adopted: another edit on this page took over while it was being sent.");
            return false;
        }
        var adopted = TakeOutcome(outcome, draft);
        if (!adopted) AppLog.Warn($"Settings change was not adopted by the page (driver outcome: {outcome}).");
        if (!adopted) RefreshFromProfile();
        PerAppBindingRuntime.Shared?.Kick();
        return adopted;
    }

    private Task<SettingsApplyOutcome> SubmitAsync(Settings settings) => _applyAction!(settings);

    private bool TakeOutcome(SettingsApplyOutcome outcome, int draft) => TryAdoptApplied(outcome, draft);

    private bool TryAdoptApplied(SettingsApplyOutcome outcome, int draft)
    {
        if (draft != _draftGeneration || _unsubmitted != DraftGroup.None || !outcome.IsLive
            || outcome.Prepared is not { } prepared) return false;
        var applied = prepared.Settings.Profiles.FirstOrDefault(p => p.Tablet == _profile.Tablet);
        if (applied is null) return false;
        _settings = prepared.Settings;
        _profile = applied;
        RefreshFromProfile();
        return true;
    }

    /// <summary>Remove this tablet's saved profile. Forget now lives on the Home tablet cards (#575);
    /// this command + <c>_forgetAction</c> stay wired for a future non-dynamics tray dialog, but no view
    /// currently binds it.</summary>
    [RelayCommand]
    private async Task Forget()
    {
        if (_forgetAction != null) await _forgetAction();
    }

    // ── Pen input toggles (#469): per-profile BindingSettings flags applied on change ────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PressureDisabledNote))]
    private bool _disablePressure;
    [ObservableProperty] private bool _disableTilt;
    /// <summary>Version 25: Double Click Fix UI value 0..100 (Off = 0 mm, Default 50 = 1.0 mm, Large 100 = 2.0 mm).</summary>
    [ObservableProperty] private double _tipDoubleClickDistance = ClickJitterGate.UiDefault;
    [ObservableProperty] private bool _dragBindingsEnabled;
    [ObservableProperty] private bool _disablePenTip;
    /// <summary>R18: the eraser end off — OTD's eraser is a binding (<c>BindingSettings.EraserButton</c>), so
    /// "off" clears it, stashing the old one like the tip (#493).</summary>
    [ObservableProperty] private bool _disableEraser;

    /// <summary>R18 wrote "pressure off" as a flat 30% curve. Version 1 replaces it with the manual pressure
    /// below; a profile still holding that flat curve is read as "pressure off" and rewritten.</summary>
    public const double LegacyFixedPressure = 0.30;

    // ---- Version 1: Manual Pen Tip / Eraser Pressure, used while pressure sensitivity is off --------
    [ObservableProperty] private double _manualTipPressure = PressureCurveProfile.ManualPressure.DefaultValue;
    [ObservableProperty] private double _manualEraserPressure = PressureCurveProfile.ManualPressure.DefaultValue;
    private bool _skipManualPersist, _legacyFlatPending;
    public string ManualTipPressureText => $"{Math.Round(ManualTipPressure * 100):0}%";
    public string ManualEraserPressureText => $"{Math.Round(ManualEraserPressure * 100):0}%";
    partial void OnManualTipPressureChanged(double value) { OnPropertyChanged(nameof(ManualTipPressureText)); PersistManual(); }
    partial void OnManualEraserPressureChanged(double value) { OnPropertyChanged(nameof(ManualEraserPressureText)); PersistManual(); }

    /// <summary>Typed percentage (0–100) for the numeric boxes.</summary>
    public double ManualTipPercent { get => Math.Round(ManualTipPressure * 100); set => ManualTipPressure = Math.Clamp(value, 0, 100) / 100; }
    public double ManualEraserPercent { get => Math.Round(ManualEraserPressure * 100); set => ManualEraserPressure = Math.Clamp(value, 0, 100) / 100; }

    private PressureCurveProfile.ManualPressure CurrentManual => new(DisablePressure, ManualTipPressure, ManualEraserPressure);

    private void PersistManual()
    {
        OnPropertyChanged(nameof(ManualTipPercent)); OnPropertyChanged(nameof(ManualEraserPercent));
        if (_skipManualPersist || _skipPenInputPersist) return;
        AppSettings.Set($"ManualTipPressure:{_profile.Tablet}", ManualTipPressure.ToString(System.Globalization.CultureInfo.InvariantCulture));
        AppSettings.Set($"ManualEraserPressure:{_profile.Tablet}", ManualEraserPressure.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _ = ApplySettingsChange(p =>
            PressureCurveProfile.Write(_settings, _profile.Tablet ?? "", WrittenDynamics(), enable: true, CurrentManual, eraser: EraserCurve));
    }
    private bool _skipPenInputPersist;

    /// <summary>Backup slot (per tablet, persisted) for the tip binding stashed while the tip is
    /// disabled, so turning the tip back on restores exactly what was there — mirrors the aux master
    /// toggle's stash (#493).</summary>
    private string TipBackupKey => $"TipBackup:{_profile.Tablet}";

    /// <summary>Shown on the Pressure Dynamics tab when pressure is disabled — the curve then has no
    /// effect, because the output stage drops pressure entirely (#469).</summary>
    public bool PressureDisabledNote => DisablePressure;

    /// <summary>V36 item 57: the Pressure Off/On switch in the Manual Pressure box (On = pressure sensitivity on).</summary>
    public bool PressureOn
    {
        get => !DisablePressure;
        set { if (DisablePressure == value) DisablePressure = !value; }
    }

    /// <summary>V36 item 57: the Pen page's "Colour palette / Radial menu" switch (true = Radial menu shown).</summary>
    [ObservableProperty] private bool _penWheelShowsRadial;

    /// <summary>R18: OTD's own DisablePressure only stops the output stage from setting pressure (apps then
    /// see no pressure at all, not 30%). So the switch is realised in our Pen Dynamics filter instead: a flat
    /// curve (Minimum = Maximum = 0.30) gives every pressed sample exactly 30% in the daemon, for every app and
    /// both pen ends, with OTD's flag kept off. The user's Tip Feel curve is stashed and comes back when the
    /// switch goes off. Scribble and the live bars read the same filter settings, so they agree.</summary>
    partial void OnDisablePressureChanged(bool value)
    {
        OnPropertyChanged(nameof(PressureOn));
        if (_skipPenInputPersist) return;
        _ = ApplySettingsChange(p =>
        {
            p.BindingSettings.DisablePressure = false;
            PressureCurveProfile.Write(_settings, _profile.Tablet ?? "", WrittenDynamics(), enable: true, CurrentManual, eraser: EraserCurve);
        });
        AppSettings.Set(CurveBackupKey, "");
    }

    private string CurveBackupKey => $"CurveBackup:{_profile.Tablet}";

    /// <summary>The flat curve that stands for "pressure sensitivity off".</summary>
    public static readonly PressureCurveSettings FixedPressureCurve =
        new(Softness: 0, InputMinimum: 0, InputMaximum: 1, Minimum: LegacyFixedPressure, Maximum: LegacyFixedPressure,
            MinApproach: PressureMinApproach.Clamp);

    public static bool IsFixedPressureCurve(PressureCurveSettings c) =>
        Math.Abs(c.Minimum - LegacyFixedPressure) < 1e-4 && Math.Abs(c.Maximum - LegacyFixedPressure) < 1e-4;

    /// <summary>What goes into the filter: the fixed curve while pressure is off, else the user's curve.</summary>
    private PenDynamicsSettings WrittenDynamics() =>
        new(Curve, PressureSmoothing, PositionSmoothing, SmoothAfterCurve);

    partial void OnDisableEraserChanged(bool value)
    {
        if (_skipPenInputPersist) return;
        _ = SetEraserDisabledAsync(value);
    }

    private string EraserBackupKey => $"EraserBackup:{_profile.Tablet}";

    private async Task SetEraserDisabledAsync(bool disabled)
    {
        if (_applyAction == null) return;
        if (disabled)
        {
            if (!PenSwitchBinding.IsOff(_profile.BindingSettings.EraserButton))
                AppSettings.Set(EraserBackupKey, JsonConvert.SerializeObject(_profile.BindingSettings.EraserButton));
            // Version 1: off everywhere except this app's own window (so the switch stays reachable).
            await ApplySettingsChange(p => p.BindingSettings.EraserButton = PenSwitchBinding.MakeOwnWindowBinding());
        }
        else
        {
            PluginSettingStore? restored = null;
            var backup = AppSettings.Get(EraserBackupKey);
            if (!string.IsNullOrEmpty(backup))
            {
                try { restored = JsonConvert.DeserializeObject<PluginSettingStore>(backup); } catch { }
            }
            restored ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Eraser);
            var one = RadialMenuShare.Current(_profile.Tablet ?? "", EditorAllBindings());   // #170 review: the kept copy may hold an older menu
            await ApplySettingsChange(p =>
            {
                p.BindingSettings.EraserButton = restored;
                if (one != null) RadialMenuShare.Unify(p.BindingSettings, one);
            });
            AppSettings.Set(EraserBackupKey, "");
        }
    }

    /// <summary>V31 (task list L7.18): the Pen page's Tilt switch. On while tilt is on: the other way round from the
    /// "Turn tilt off" tick box it replaces, which is what the profile stores (DisableTilt).</summary>
    public bool TiltOn
    {
        get => !DisableTilt;
        set => DisableTilt = !value;
    }

    partial void OnDisableTiltChanged(bool value)
    {
        OnPropertyChanged(nameof(TiltOn));
        RefreshLiveTiltPreview();   // V36 item 81: the picture and readouts follow the switch at once
        if (_skipPenInputPersist) return;
        _ = ApplySettingsChange(p => p.BindingSettings.DisableTilt = value);
    }

    // ── V36 item 24 step 2 (Digital Groceries 21 Dec 2026, the owner's edited Tilt & rotation picture): Barrel rotation switch and the
    // Tilt sensitivity / Tilt offset ("Use how I hold the pen") / Rotation offset sliders. ──
    [ObservableProperty] private bool _disableRotation;

    /// <summary>The Barrel rotation switch: on while Mac apps receive the Art Pen's barrel rotation (the profile stores DisableRotation).</summary>
    public bool BarrelRotationOn
    {
        get => !DisableRotation;
        set => DisableRotation = !value;
    }

    partial void OnDisableRotationChanged(bool value)
    {
        OnPropertyChanged(nameof(BarrelRotationOn));
        RefreshLiveTiltPreview();   // V36 item 81: the rotation readout follows the switch at once
        if (_skipPenInputPersist) return;
        _ = ApplySettingsChange(p => p.BindingSettings.DisableRotation = value);
    }

    private TiltShape _tiltShape = TiltShape.Default;
    private bool _skipTiltShapePersist;
    private readonly TrailingDebounce _tiltShapeDebounce = new(300, "tilt shape");
    private System.Numerics.Vector2? _lastRawTilt;

    /// <summary>Tilt sensitivity slider, 50-200 % (100 % = as the pen reports it).</summary>
    public double TiltSensitivityPercent
    {
        get => Math.Round(_tiltShape.Sensitivity * 100);
        set => SetTiltShape(_tiltShape with { Sensitivity = Math.Clamp(value, 50, 200) / 100.0 });
    }
    // V36 item 48 T3 (the owner's test 23 Dec 2026: "The 3 Tilt sensitivity values can not be added by click and type with the keyboard.
    // Make it possible."): the three boxes take a typed number (point or comma, % or ° may be typed), clamped to the slider's range; anything
    // else puts the old value back.
    public string TiltSensitivityText
    {
        get => $"{TiltSensitivityPercent:0}%";
        set { if (TypedValue.TryParse(StripUnit(value), 50, 200, 0, out var v)) TiltSensitivityPercent = v; OnPropertyChanged(); }
    }

    /// <summary>Tilt offset slider, 0-60°: how much of the resting hold is taken away (its direction comes from "Use how I hold the pen").</summary>
    public double TiltOffsetDegrees
    {
        get => Math.Round(_tiltShape.OffsetAmount);
        set => SetTiltShape(_tiltShape.WithOffsetAmount(value));
    }
    public string TiltOffsetText
    {
        get => $"{TiltOffsetDegrees:0}°";
        set { if (TypedValue.TryParse(StripUnit(value), 0, 60, 0, out var v)) TiltOffsetDegrees = v; OnPropertyChanged(); }
    }

    /// <summary>Rotation offset slider, -180 to 180°.</summary>
    public double RotationOffsetDegrees
    {
        get => Math.Round(_tiltShape.RotationOffset);
        set => SetTiltShape(_tiltShape with { RotationOffset = Math.Clamp(Math.Round(value), -180, 180) });
    }
    public string RotationOffsetText
    {
        get => $"{RotationOffsetDegrees:0}°";
        set { if (TypedValue.TryParse(StripUnit(value), -180, 180, 0, out var v)) RotationOffsetDegrees = v; OnPropertyChanged(); }
    }

    private static string StripUnit(string? text) => (text ?? "").Replace("°", "").Replace("%", "").Trim();

    /// <summary>V36 item 48 (the owner's picture 23 Dec 2026: the button is always a bright raised key): pressed before the pen has reported a
    /// tilt, it does nothing but the view shows its tooltip ("Hold the pen over the tablet ... then press").</summary>
    public event Action? UseMyHoldNeedsPen;

    /// <summary>"Use how I hold the pen" works once the pen has reported a tilt on this page.</summary>
    public bool CanUseMyHold => _lastRawTilt != null;

    [RelayCommand]
    private void UseMyHold()
    {
        if (_lastRawTilt is not { } t) { AppLog.Info("Tilt offset: 'Use how I hold the pen' pressed before the pen reported a tilt."); UseMyHoldNeedsPen?.Invoke(); return; }
        SetTiltShape(_tiltShape.WithHold(t));
        AppLog.Info($"Tilt offset: the present hold ({t.X:0}°, {t.Y:0}°) now counts as upright for {_profile.Tablet}.");
    }

    internal TiltShape CurrentTiltShape => _tiltShape;

    private void SetTiltShape(TiltShape shape, bool persist = true)
    {
        _tiltShape = shape;
        foreach (var n in new[] { nameof(TiltSensitivityPercent), nameof(TiltSensitivityText), nameof(TiltOffsetDegrees), nameof(TiltOffsetText),
                     nameof(RotationOffsetDegrees), nameof(RotationOffsetText) })
            OnPropertyChanged(n);
        if (!persist || _skipTiltShapePersist || _skipPenInputPersist || _applyAction == null || _settings == null) return;
        _tiltShapeDebounce.Schedule(PersistTiltShapeAsync);
    }

    private async Task PersistTiltShapeAsync()
    {
        var shape = _tiltShape;
        await ApplySettingsChange(p => PressureCurveProfile.WriteTiltShape(_settings, p.Tablet ?? "", shape));
        AppLog.Info($"Tilt & rotation: sensitivity {shape.Sensitivity:0.00}, offset ({shape.OffsetX:0.#}°, {shape.OffsetY:0.#}°), rotation offset {shape.RotationOffset:0}° for {_profile.Tablet}.");
    }

    public string TiltTabBarrelLabel => Localizer.Te("tilt.barrel", "Barrel rotation");
    public string TiltTabBarrelHint => Localizer.Te("tilt.barrel_hint", "Art Pen only. Turning the pen turns the brush in Mac apps.");
    public string TiltTabSensitivityLabel => Localizer.Te("tilt.sensitivity", "Tilt sensitivity");
    public string TiltTabOffsetLabel => Localizer.Te("tilt.offset", "Tilt offset");
    public string TiltTabUseHoldText => Localizer.Te("tilt.use_hold", "Use how I hold the pen");
    public string TiltTabUseHoldTip => Localizer.Te("tilt.use_hold_tip", "Hold the pen over the tablet the way you usually do, then press: that hold then counts as upright.");
    public string TiltTabRotationOffsetLabel => Localizer.Te("tilt.rotation_offset", "Rotation offset");

    partial void OnTipDoubleClickDistanceChanged(double value)
    {
        if (_skipPenInputPersist) return;
        var display = (int)Math.Round(Math.Clamp(value, ClickJitterGate.UiOff, ClickJitterGate.UiMax));
        if (Math.Abs(display - value) > 0.001)
        {
            TipDoubleClickDistance = display;
            return;
        }
        PersistDoubleClickFix(display);
    }

    /// <summary>TASKS #15 (Digital Groceries, option B): the slider edits the selected profile's own copy (All, an app or a pen).</summary>
    private Task<bool> PersistDoubleClickFix(int display) =>
        ApplyBindingMutationAsync(b =>
        {
            b.DoubleClickFix = display;
            b.TipDoubleClickDistance = DoubleClickState.DefaultMoveTolerance;
        });

    /// <summary>Digital Groceries 9 Nov: the "Default" label under the Double Click Fix slider is a button. It gives the
    /// selected profile its own value of 50 (Default), even when it already showed 50 from All.</summary>
    [RelayCommand]
    private async Task ResetDoubleClickFix()
    {
        if (_applyAction == null) return;
        _skipPenInputPersist = true;
        try { TipDoubleClickDistance = ClickJitterGate.UiDefault; }
        finally { _skipPenInputPersist = false; }
        if (await PersistDoubleClickFix(ClickJitterGate.UiDefault))
            ActionConfirmation.Show("confirm.double_click_reset", "Double Click Fix reset");
    }

    /// <summary>TASKS #15: show the selected profile's (All, app or extra pen) own Double Click Fix, or All's
    /// when it has none. Called on load and on every profile switch; never writes anything back.</summary>
    internal void LoadDoubleClickFixFromSelection()
    {
        var was = _skipPenInputPersist;
        _skipPenInputPersist = true;
        try { TipDoubleClickDistance = DoubleClickFixDisplay(WorkingBindings(), DoubleClickFixFallback()); }
        finally { _skipPenInputPersist = was; }
    }

    /// <summary>What a profile without its own Double Click Fix uses, as the runtime resolves it: an extra
    /// pen falls back to the selected app (then All), an app falls back to All.</summary>
    private int? DoubleClickFixFallback()
    {
        var all = EditorAllBindings().DoubleClickFix;
        if (!string.IsNullOrEmpty(SelectedPenKey) && !string.IsNullOrEmpty(SelectedAppBundleId)
            && PerAppBindingStore.Find(_profile.Tablet ?? "", SelectedAppBundleId!) is { } app)
            return PerAppBindingRuntime.EffectiveDoubleClickFix(app.Bindings.DoubleClickFix, all);
        return all;
    }

    /// <summary>TASKS #15: the slider value for a profile's table, with All's table as the fallback.</summary>
    internal static int DoubleClickFixDisplay(BindingSettings working, BindingSettings all) =>
        DoubleClickFixDisplay(working, all.DoubleClickFix);

    /// <summary>TASKS #15: the slider value for a profile's table, with <paramref name="fallback"/> when it has none.</summary>
    internal static int DoubleClickFixDisplay(BindingSettings working, int? fallback) =>
        ClickJitterGate.ResolveSavedDisplay(PerAppBindingRuntime.EffectiveDoubleClickFix(working.DoubleClickFix, fallback));

    partial void OnDragBindingsEnabledChanged(bool value)
    {
        if (_skipPenInputPersist) return;
        _ = ApplySettingsChange(p => p.BindingSettings.EnableDragBindings = value);
    }

    partial void OnDisablePenTipChanged(bool value)
    {
        if (_skipPenInputPersist) return;
        _ = SetPenTipDisabledAsync(value);
    }

    /// <summary>Disable the pen tip by clearing its binding — OTD has no "disable tip" flag; the tip is
    /// a binding (<c>BindingSettings.TipButton</c>), so "off" means no binding. The prior binding is
    /// stashed so turning the tip back on restores exactly what was there, falling back to the Adaptive
    /// (Tip) default if there's no usable stash (#493).</summary>
    private async Task SetPenTipDisabledAsync(bool disabled)
    {
        if (_applyAction == null) return;
        if (disabled)
        {
            if (!PenSwitchBinding.IsOff(_profile.BindingSettings.TipButton))
                AppSettings.Set(TipBackupKey, JsonConvert.SerializeObject(_profile.BindingSettings.TipButton));
            // Version 1: off everywhere except this app's own window (so the switch stays reachable).
            await ApplySettingsChange(p => p.BindingSettings.TipButton = PenSwitchBinding.MakeOwnWindowBinding());
        }
        else
        {
            var backup = AppSettings.Get(TipBackupKey);
            PluginSettingStore? restored = null;
            if (!string.IsNullOrEmpty(backup))
            {
                try { restored = JsonConvert.DeserializeObject<PluginSettingStore>(backup); }
                catch { /* corrupt stash — fall back to the default below */ }
            }
            restored ??= PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.Tip);
            var one = RadialMenuShare.Current(_profile.Tablet ?? "", EditorAllBindings());   // #170 review: the kept copy may hold an older menu
            await ApplySettingsChange(p =>
            {
                p.BindingSettings.TipButton = restored;
                if (one != null) RadialMenuShare.Unify(p.BindingSettings, one);
            });
            AppSettings.Set(TipBackupKey, "");
        }
    }

    private void RefreshFromProfile()
    {
        // Output mode
        OutputModePath = _profile.OutputMode?.Path ?? "Not set";
        OutputModeShort = OutputModePath.Split('.').LastOrDefault() ?? OutputModePath;

        var isWinInk = OutputModePath.Contains("WinInk", StringComparison.OrdinalIgnoreCase);

        _skipOutputModeChange = true;
        // Detect the movement direction from the mode-path name, so OTD's NATIVE modes
        // (OpenTabletDriver.Desktop.Output.AbsoluteMode/RelativeMode) are recognised as well as the
        // WinInk modes — both carry the word "Absolute"/"Relative" (#140). For a WinInk path this is the
        // same result the old exact-match gave, so Windows behaviour is unchanged.
        IsAbsoluteOutputMode = OutputModePath.Contains("Absolute", StringComparison.OrdinalIgnoreCase);
        IsRelativeOutputMode = OutputModePath.Contains("Relative", StringComparison.OrdinalIgnoreCase);
        // "Don't use Windows Ink" is on whenever a Windows tablet is on a non-WinInk mode — either
        // direction (#549).
        DisableWindowsInk = OperatingSystem.IsWindows() && !isWinInk;
        _skipOutputModeChange = false;

        // "Fix output mode → Windows Ink" is a Windows-only remediation (VMulti + WinInk). Off-Windows the
        // native mode is the correct output, so there's nothing to fix. On Windows it's fixable when the
        // mode isn't already a WinInk one — UNLESS the user deliberately opted out via the "Don't use
        // Windows Ink" sub-option, in which case nagging them to undo it would be wrong (#549).
        CanFixOutputMode = OperatingSystem.IsWindows() && !isWinInk && _applyAction != null
            && !WinInkAutoOptOut.IsOptedOut(_profile.Tablet);

        // Bindings — pen switches (tip, eraser, barrel buttons)
        var bindings = _profile.BindingSettings;
        RefreshPenSwitchRows();

        // Pen input toggles (#469) — load without re-persisting.
        _skipPenInputPersist = true;
        // R18: off = our fixed 30% curve (or OTD's own flag on a profile saved by an older build).
        var pcRead = PressureCurveProfile.Read(_settings, _profile.Tablet ?? "");
        var manual = PressureCurveProfile.ReadManual(_settings, _profile.Tablet ?? "");
        DisablePressure = bindings.DisablePressure || manual.On || (pcRead is { } r0 && IsFixedPressureCurve(r0.Dynamics.Curve));
        _skipManualPersist = true;
        ManualTipPressure = manual.On ? manual.Tip : SavedManual("ManualTipPressure", manual.Tip);
        ManualEraserPressure = manual.On ? manual.Eraser : SavedManual("ManualEraserPressure", manual.Eraser);
        _skipManualPersist = false;
        _legacyFlatPending = !manual.On && pcRead is { } r1 && IsFixedPressureCurve(r1.Dynamics.Curve);
        DisableEraser = PenSwitchBinding.IsOff(bindings.EraserButton);
        DisableTilt = bindings.DisableTilt;
        DisableRotation = bindings.DisableRotation;
        _skipTiltShapePersist = true;
        SetTiltShape(PressureCurveProfile.ReadTiltShape(_profile), persist: false);
        _skipTiltShapePersist = false;
        // TASKS #15: each profile shows its own Double Click Fix; one without its own value shows All's.
        LoadDoubleClickFixFromSelection();
        DragBindingsEnabled = bindings.EnableDragBindings;
        // The tip is disabled when it has no binding (#493). Derived from the profile so it stays in
        // sync when the tip binding is edited directly on the pen-switch card.
        DisablePenTip = PenSwitchBinding.IsOff(bindings.TipButton);
        _skipPenInputPersist = false;
        OnPropertyChanged(nameof(PressureDisabledNote));

        // ExpressKeys — editable single-key bindings. While mapping is suspended we show the stashed
        // bindings (greyed) so the user still sees what will come back.
        RebuildAuxButtonsFromWorking();

        // Wheel bindings — rotation (CW/CCW) + wheel buttons + thresholds per wheel.
        RefreshWheels();

        // Filters + raw JSON view (also refreshed after a dynamics toggle/edit persists, so the
        // Filters tab reflects the DynamicsFilter's enabled state without a manual Refresh).
        UpdateFiltersDisplay();

        // Active-area diagram (full + effective area + mapped display).
        RefreshTabletArea();

        // Pen dynamics — curve + smoothing (load without triggering a persist)
        var pc = PressureCurveProfile.Read(_settings, _profile.Tablet ?? "");
        var dynamics = pc?.Dynamics ?? PenDynamicsSettings.Default;
        _skipCurvePersist = true;
        // R18: while pressure is off the filter holds the flat 30% curve; the Feel controls show the user's
        // stashed curve, which comes back when the switch goes off.
        Curve = IsFixedPressureCurve(dynamics.Curve) ? StashedCurve() ?? PressureCurveSettings.Default : dynamics.Curve;
        // Clamp both to their slider ceilings (#487, #496) so a profile saved with a heavier value (or one
        // set by another tool) reads back within the usable range.
        PressureSmoothing = Math.Min(dynamics.PressureSmoothing, PenSmoothing.MaxPressureSmoothingAmount);
        PositionSmoothing = Math.Min(dynamics.PositionSmoothing, PenSmoothing.MaxPositionSmoothingAmount);
        // Order is no longer user-configurable (#558): pressure smoothing always runs after the curve.
        SmoothAfterCurve = true;
        LoadEraserCurve();   // V29 #180: the eraser's own feel (the tip's until the profile has one)
        _skipCurvePersist = false;
        // Version 1: a profile saved by R18 still holds the flat 30% curve; rewrite it once as the user's curve
        // plus the manual pressure.
        if (_legacyFlatPending && _applyAction != null)
        {
            _legacyFlatPending = false;
            _ = ApplySettingsChange(p =>
                PressureCurveProfile.Write(_settings, _profile.Tablet ?? "", WrittenDynamics(), enable: true, CurrentManual, eraser: EraserCurve));
        }
        CanEditPressure = _applyAction != null;
        NotifyDynamicsStatus();

        // Hover limit (#188) — load without triggering a persist.
        var hover = HoverProfile.Read(_settings, _profile.Tablet ?? "");
        _skipHoverPersist = true;
        MaxHoverDistance = hover?.MaxHoverDistance ?? DefaultMaxHoverDistance;
        HoverLimitEnabled = hover?.Enabled ?? false;
        NearProximityOnly = hover?.NearProximityOnly ?? false;
        _skipHoverPersist = false;
        CanEditHover = _applyAction != null;

        // #40: smoother fast curves (in-between points) — load without triggering a persist.
        _skipInBetweenPersist = true;
        SmootherCurves = InBetweenProfile.IsOn(_settings, _profile.Tablet ?? "");
        _skipInBetweenPersist = false;

        // Discussion #31: touch trackpad switch (PTH-651 only) — load without triggering a persist.
        _skipTouchPersist = true;
        TouchTrackpadAvailable = Domain.TouchTrackpad.Wanted(_profile);
        TouchTrackpadEnabled = Domain.TouchTrackpad.IsOn(_profile,
            _deviceData is not Services.IConnectionState c || c.IsAppOwnedDaemon);
        TouchSpeed = Domain.TouchTrackpad.ReadSpeed(_profile);
        ScrollMomentum = Domain.TouchTrackpad.ReadMomentum(_profile);
        LoadTouchOptions(Domain.TouchTrackpad.ReadOptions(_profile));
        _skipTouchPersist = false;

        RefreshCalibrationStatus();
    }

    /// <summary>Recomputes the Filters-tab list and the raw-JSON view from the current
    /// <see cref="_profile"/>. Called on a full refresh and again after a dynamics edit persists,
    /// so the Filters tab tracks the DynamicsFilter's enabled state without a manual Refresh.</summary>
    private void UpdateFiltersDisplay()
    {
        Filters.Clear();
        foreach (var f in _profile.Filters)
        {
            var path = f?.Path ?? "Unknown";
            var typeName = path.Split('.').LastOrDefault() ?? "Unknown";
            Filters.Add(new FilterCardViewModel(
                title: FriendlyFilterName(typeName),
                fullPath: path,
                enabled: f?.Enable ?? true,
                origin: ProfileFilterMaintenance.Classify(path),
                toggle: _applyAction == null ? null : on => _ = PersistUserFilterAsync(path, on)));
        }
        HasFilters = Filters.Count > 0;

        RawJson = JsonConvert.SerializeObject(_profile, Formatting.Indented);
    }

    /// <summary>Maps our plugin filter class names to the friendly labels they carry as
    /// <c>[PluginName]</c> in the plugin; anything else (third-party filters) keeps its type name.</summary>
    private static string FriendlyFilterName(string typeName) => typeName switch
    {
        "DynamicsFilter" => "Pen Dynamics",
        "HoverFilter" => "Hover Limit",
        "CalibrationFilter" => "Calibration",
        "RingGestureGate" => "Ring Gesture Gate",
        "PenScrollFilter" => "Pen scroll",
        "PenZoomFilter" => "Pen zoom",
        "TouchTrackpadFilter" => "Touch trackpad",
        _ => typeName,
    };

    [RelayCommand]
    private async Task FixOutputMode()
    {
        if (await SetOutputMode(WinInkAbsoluteModePath))
            ActionConfirmation.Show("confirm.output_mode_fixed", "Output mode fixed");
    }

    /// <summary>Map the tablet to the currently-selected display. Called automatically when the user picks
    /// a display in the diagram (there's no separate Apply button — the pick applies immediately).</summary>
    private async Task ApplyDisplayAsync()
    {
        var display = Displays.FirstOrDefault(d => d.Number == SelectedDisplayNumber);
        if (_applyAction == null || _settings == null || display == null) return;
        AllDisplaysChosen = false;   // the artist picked one monitor

        // Same mapping the tray's "Switch display" uses — aspect-locked, full-monitor (#187).
        await ApplySettingsChange(p => DisplayMappingApplier.ApplyToProfile(p, _tabletDigitizer, display, Displays));
    }

    /// <summary>Re-read the connected monitors from Windows (manual Refresh or a live display change).</summary>
    [RelayCommand]
    private void RefreshDisplays()
    {
        var keep = SelectedDisplayNumber;
        Displays = DisplayEnumerator.Enumerate();
        // A display hot-plug moves the selection programmatically — suppress auto-apply so re-enumerating
        // monitors never silently remaps the tablet.
        _suppressMappingApply = true;
        SelectedDisplayNumber =
            (keep != null && Displays.Any(d => d.Number == keep)) ? keep
            : DefaultSelectedDisplay();
        _suppressMappingApply = false;
        RefreshTabletArea(); // displays changed → recompute the mapped-display side of the diagram

        // "All displays" was chosen: follow the new monitor layout (hot-plug / rearrange).
        if (AllDisplaysChosen && _applyAction != null && Displays.Count > 0 && !IsAllDisplaysMapped)
            AutoRefitAllDisplays();
        else
            MaybeRefitAllDisplays();
    }

    [RelayCommand]
    private void OpenDisplaySettings()
    {
        Services.PlatformShell.OpenDisplaySettings();
    }

    /// <summary>The display the profile is currently mapped to (full-monitor match), or null.</summary>
    private int? CurrentlyMappedNumber() => DisplayMappingApplier.CurrentlyMapped(_profile, Displays)?.Number;

    /// <summary>The display to pre-select in the picker. A clean mapping selects its monitor; a custom /
    /// off-screen mapping selects nothing (so the diagram doesn't fake a clean pick — the warning guides
    /// the user to choose); no mapping falls back to the primary as a sensible starting point.</summary>
    private int? DefaultSelectedDisplay() => DisplayMappingApplier.IsAllDisplays(_profile, Displays) ? null
        : DisplayMappingApplier.ClassifyMapping(_profile, Displays) switch
    {
        DisplayMappingValidity.Clean => CurrentlyMappedNumber(),
        DisplayMappingValidity.Custom or DisplayMappingValidity.OffScreen => null,
        _ => Displays.FirstOrDefault(d => d.IsPrimary)?.Number ?? Displays.FirstOrDefault()?.Number,
    };

    private void RefreshPenSwitchRows()
    {
        var bindings = WorkingBindings();
        var canEdit = _applyAction != null;
        var rows = new List<PenSwitchRowViewModel>
        {
            new(PenSwitchKind.Tip, 1, bindings.TipButton, canEdit, ApplyPenSwitchBindingAsync),
            new(PenSwitchKind.Eraser, 1, bindings.EraserButton, canEdit, ApplyPenSwitchBindingAsync,
                _editBinding != null ? ChoosePenButtonActionAsync : null),   // V28 #78: the eraser end too
        };
        // V36 item 68: a pen button's own press can be turned Off (its action is kept aside, as an Off ExpressKey's is).
        var penOff = AuxKeyOffStore.Load(PenButtonOffScope());
        for (int i = 0; i < bindings.PenButtons.Count; i++)
            rows.Add(new(PenSwitchKind.PenButton, i + 1, AuxKeyOffStore.Shown(bindings.PenButtons, penOff, i + 1), canEdit, ApplyPenSwitchBindingAsync,
                _editBinding != null ? ChoosePenButtonActionAsync : null));
        // V35 #342 / #342b: each pen button's long press and double press, with their Off/On switches.
        var pressNames = KeyNameStore.Load(KeyNameStore.ScopeOf(AuxKeyOffScope()));   // V35 #358
        foreach (var r in rows.Where(r => r.Kind == PenSwitchKind.PenButton))
        {
            r.MainName = pressNames.GetValueOrDefault(KeyNameStore.PenPressKey(r.PenButtonIndex, (int)PenPress.Main));
            r.LongName = pressNames.GetValueOrDefault(KeyNameStore.PenPressKey(r.PenButtonIndex, (int)PenPress.Long));
            r.DoubleName = pressNames.GetValueOrDefault(KeyNameStore.PenPressKey(r.PenButtonIndex, (int)PenPress.Double));
            r.TripleName = pressNames.GetValueOrDefault(KeyNameStore.PenPressKey(r.PenButtonIndex, (int)PenPress.Triple));
            var (longAction, longOn) = PenLongPress.Read(bindings, r.PenButtonIndex - 1);
            r.ShowPresses(longAction, longOn, PenDoublePress.Read(bindings, r.PenButtonIndex - 1),
                PenDoublePress.IsOn(bindings, r.PenButtonIndex - 1),
                PenTriplePress.Read(bindings, r.PenButtonIndex - 1),
                PenTriplePress.IsOn(bindings, r.PenButtonIndex - 1));
            r.ChooseDoublePressAsync = _editBinding != null ? ChooseDoublePressAsync : null;
            r.ChooseTriplePressAsync = _editBinding != null ? ChooseTriplePressAsync : null;
            r.ChooseLongPressAsync = _editBinding != null ? ChooseLongPressAsync : null;
            r.SetLongPressOnAsync = SetLongPressOnAsync;
            r.SetDoublePressOnAsync = SetDoublePressOnAsync;
            r.SetTriplePressOnAsync = SetTriplePressOnAsync;
            var mainOn = AuxKeyOffStore.IsOn(penOff, r.PenButtonIndex);   // V36 item 68
            r.MainIsOn = () => mainOn;
            r.SetMainOnAsync = SetPenMainOnAsync;
            r.Actions = AppActions.For(SelectedAppBundleId);        // V35 #358: the Application row's actions, as on the ExpressKeys
            r.ChooseAppActionAsync = ChoosePenAppActionAsync;
            r.ClearPressAsync = ClearPenPressAsync;
            r.RefreshDoublePress();
        }
        if (rows.Count > 0) rows[0].IsFirst = true; // suppresses the leading divider in the merged card
        RefreshRadialSpot();                        // TASKS #63: the radial picture follows the same table

        // Expose each switch by slot so the visual pen diagram can bind tip/eraser/buttons (#pen-switch-diagram).
        PenTipRow = rows[0];
        PenEraserRow = rows[1];
        // V36 item 57: the Eraser's menu turns the eraser off and on (no switch beside it on the page any more).
        PenEraserRow.MainIsOn = () => !DisableEraser;
        PenEraserRow.SetMainOnAsync = (_, on) => { DisableEraser = !on; return Task.CompletedTask; };
        // ... and offers the same presets as the ExpressKeys (the owner: "the same preset options as the ExpressKeys including On or Of").
        foreach (var end in new[] { PenEraserRow })   // V36 item 69: the Eraser only; the tip has no menu (the owner: "the pen tip should do only 1 thing always")
        {
            end.Actions = AppActions.For(SelectedAppBundleId);
            end.ChooseAppActionAsync = ChoosePenEndAppActionAsync;
            end.ClearPressAsync = ClearPenEndAsync;
        }
        var buttons = rows.Skip(2).ToList();
        PenButton1Row = buttons.ElementAtOrDefault(0);
        PenButton2Row = buttons.ElementAtOrDefault(1);
        PenButton3Row = buttons.ElementAtOrDefault(2);
        RefreshSelectedPenRow();       // V35 #342b: the one card shows the chosen button
        RefreshHoldChoice(bindings);   // V29 #160
    }

    /// <summary>Wacom-style action picker for a pen side switch (macOS): the same editor the express keys use
    /// (keystroke incl. ⌘, mouse button, scroll). "Clear" leaves the switch doing nothing.</summary>
    private async Task ChoosePenButtonActionAsync(PenSwitchRowViewModel row)
    {
        if (_editBinding == null) return;
        var initial = AuxKeyBinding.ReadBinding(row.Store) ?? AuxBinding.Unbound;
        var table = !string.IsNullOrEmpty(SelectedPenKey) ? $"extra pen '{SelectedPenKey}'"
            : !string.IsNullOrEmpty(SelectedAppBundleId) ? $"application '{SelectedAppBundleId}'" : "All";
        var name = row.Kind == PenSwitchKind.Eraser ? "Eraser" : $"Pen button {row.PenButtonIndex}";   // V28 #78
        AppLog.Info($"{name} on '{TabletName}' ({table} table): Change… opened, stored binding is '{row.Store?.Path ?? "none"}'.");
        AuxBinding? result;
        using (BindingEditorContext.AppActionsScope(row.Kind == PenSwitchKind.PenButton ? AppActions.For(SelectedAppBundleId) : null))   // V35 #358, as an ExpressKey's Edit…
        using (BindingEditorContext.KeyboardSettingsScope(OpenKeyboardSettingsRequested))   // V35 #342b
            result = await _editBinding(initial, name);
        if (result == null) { AppLog.Info($"{name}: editor cancelled, nothing changed."); return; }
        if (initial.IsBound && result == initial)   // no change: keeps extra settings (e.g. pen scroll speed)
        {
            AppLog.Info($"{name}: the chosen binding is the same as the current one, nothing to apply.");
            return;
        }
        // Clear (Unbound) makes no store: an empty slot is how OTD stores "this button does nothing".
        PluginSettingStore? store = result.IsBound ? AuxKeyBinding.MakeBinding(result) : null;
        AppLog.Info($"{name}: applying {(store == null ? "nothing (cleared)" : store.Path)} to the {table} table.");
        await ApplyPenSwitchBindingAsync(row.Kind, row.PenButtonIndex, store);
        RadialMenuOverlay.ReplaceLive(initial, result);   // V29 #161: an open menu shows the new slices at once
    }

    /// <summary>V35 #342: choose (or clear) a pen button's second action on a double press. Choosing one turns the switch On;
    /// Clear removes it (Off). Since V36 item 71 the editor offers the Radial menu and Colour palette too.</summary>
    private async Task ChooseDoublePressAsync(PenSwitchRowViewModel row)
    {
        if (_editBinding == null) return;
        var index = row.PenButtonIndex - 1;
        var initial = PenDoublePress.Read(WorkingBindings(), index);
        var name = $"Pen button {row.PenButtonIndex} · " + Localizer.Te("tablet.pen.double_press_title", "double press");
        AppLog.Info($"Pen button {row.PenButtonIndex} on '{TabletName}': double press editor opened (now {AuxKeyBinding.Describe(initial)}).");
        AuxBinding? result;
        // V36 item 71 (the owner 24 Dec 2026: "They should be assignable to any pen button just like the floating keyboard"): the Radial
        // menu and Colour palette tabs are offered here too (they were left out since V35 #342).
        using (BindingEditorContext.KeyboardSettingsScope(OpenKeyboardSettingsRequested))
            result = await _editBinding(initial, name);
        if (result == null) { AppLog.Info($"Pen button {row.PenButtonIndex}: double press editor cancelled."); RefreshPenSwitchRows(); return; }
        var applied = await ApplyBindingMutationAsync(b => PenDoublePress.Write(b, index, result, on: result.IsBound));
        RadialMenuOverlay.ReplaceLive(initial, result);
        if (applied) SetPenPressName(row.PenButtonIndex, PenPress.Double, null);   // V35 #358: a chosen binding has no action name
        AppLog.Info($"Pen button {row.PenButtonIndex}: double press = {(result.IsBound ? AuxKeyBinding.Describe(result) : "Off")}"
            + (applied ? ", applied and saved." : " NOT applied (see the line before)."));
        RefreshPenSwitchRows();
    }

    /// <summary>V36 item 79: choose (or clear) a pen button's third action on a triple press. Radial menu and Colour palette
    /// tabs are offered here too, same as single / double / long press.</summary>
    private async Task ChooseTriplePressAsync(PenSwitchRowViewModel row)
    {
        if (_editBinding == null) return;
        var index = row.PenButtonIndex - 1;
        var initial = PenTriplePress.Read(WorkingBindings(), index);
        var name = $"Pen button {row.PenButtonIndex} · " + Localizer.Te("tablet.pen.triple_press_title", "triple press");
        AppLog.Info($"Pen button {row.PenButtonIndex} on '{TabletName}': triple press editor opened (now {AuxKeyBinding.Describe(initial)}).");
        AuxBinding? result;
        using (BindingEditorContext.KeyboardSettingsScope(OpenKeyboardSettingsRequested))
            result = await _editBinding(initial, name);
        if (result == null) { AppLog.Info($"Pen button {row.PenButtonIndex}: triple press editor cancelled."); RefreshPenSwitchRows(); return; }
        var applied = await ApplyBindingMutationAsync(b => PenTriplePress.Write(b, index, result, on: result.IsBound));
        RadialMenuOverlay.ReplaceLive(initial, result);
        if (applied) SetPenPressName(row.PenButtonIndex, PenPress.Triple, null);
        AppLog.Info($"Pen button {row.PenButtonIndex}: triple press = {(result.IsBound ? AuxKeyBinding.Describe(result) : "Off")}"
            + (applied ? ", applied and saved." : " NOT applied (see the line before)."));
        RefreshPenSwitchRows();
    }

    /// <summary>V35 #342b: choose (or clear) a pen button's second action on a long press (Digital Groceries' mockup, 17 Dec 2026).
    /// Choosing one turns the switch On; Clear removes it (Off). Since V36 item 71 the Radial menu and Colour palette can be chosen.</summary>
    private async Task ChooseLongPressAsync(PenSwitchRowViewModel row)
    {
        if (_editBinding == null) return;
        var index = row.PenButtonIndex - 1;
        var (initial, _) = PenLongPress.Read(WorkingBindings(), index);
        var name = $"Pen button {row.PenButtonIndex} · " + Localizer.Te("tablet.pen.long_press_title", "long press");
        AppLog.Info($"Pen button {row.PenButtonIndex} on '{TabletName}': long press editor opened (now {AuxKeyBinding.Describe(initial)}).");
        AuxBinding? result;
        using (BindingEditorContext.KeyboardSettingsScope(OpenKeyboardSettingsRequested))   // V36 item 71: Radial menu and Colour palette offered here too
            result = await _editBinding(initial, name);
        if (result == null) { AppLog.Info($"Pen button {row.PenButtonIndex}: long press editor cancelled."); RefreshPenSwitchRows(); return; }
        var applied = await ApplyBindingMutationAsync(b => PenLongPress.Write(b, index, result, on: result.IsBound));
        RadialMenuOverlay.ReplaceLive(initial, result);
        if (applied) SetPenPressName(row.PenButtonIndex, PenPress.Long, null);   // V35 #358
        AppLog.Info($"Pen button {row.PenButtonIndex}: long press = {(result.IsBound ? AuxKeyBinding.Describe(result) : "Off")}"
            + (applied ? ", applied and saved." : " NOT applied (see the line before)."));
        RefreshPenSwitchRows();
    }

    /// <summary>V35 #358: an application action picked in a pen button's menu (as on an ExpressKey): that press gets the action's
    /// shortcut; a Long press or Double press is turned On.</summary>
    private async Task ChoosePenAppActionAsync(PenSwitchRowViewModel row, PenPress press, AppAction action)
    {
        var index = row.PenButtonIndex - 1;
        var own = OwnActions.Binding(action);   // V36 item 64: "Radial menu" / "Colour palette" from the search
        var binding = own ?? new AuxBinding(AuxKind.Keyboard, action.Combo, AuxKeyBinding.None, AuxKeyBinding.None);
        AppLog.Info($"Pen button {row.PenButtonIndex} ({press}): {(own != null ? "the app's own" : Actions?.App ?? "application")} action '{action.Name}' ({AuxKeyBinding.Describe(binding)}) chosen.");
        switch (press)
        {
            case PenPress.Main:
                var initial = AuxKeyBinding.ReadBinding(row.Store) ?? AuxBinding.Unbound;
                await ApplyPenSwitchBindingAsync(PenSwitchKind.PenButton, row.PenButtonIndex, AuxKeyBinding.MakeBinding(binding));
                RadialMenuOverlay.ReplaceLive(initial, binding);
                break;
            case PenPress.Long:
                await ApplyBindingMutationAsync(b => PenLongPress.Write(b, index, binding, on: true));
                break;
            case PenPress.Double:
                await ApplyBindingMutationAsync(b => PenDoublePress.Write(b, index, binding, on: true));
                break;
            case PenPress.Triple:
                await ApplyBindingMutationAsync(b => PenTriplePress.Write(b, index, binding, on: true));
                break;
        }
        SetPenPressName(row.PenButtonIndex, press, own != null ? null : action.Name);   // as an ExpressKey keeps the action's name
        RefreshPenSwitchRows();
    }

    /// <summary>V36 item 57: an application action (or the app's own Radial menu / Colour palette) chosen in the Eraser's menu.</summary>
    private async Task ChoosePenEndAppActionAsync(PenSwitchRowViewModel row, PenPress press, AppAction action)
    {
        var binding = OwnActions.Binding(action) ?? new AuxBinding(AuxKind.Keyboard, action.Combo, AuxKeyBinding.None, AuxKeyBinding.None);
        AppLog.Info($"{row.Kind}: action '{action.Name}' ({AuxKeyBinding.Describe(binding)}) chosen in its menu.");
        var initial = AuxKeyBinding.ReadBinding(row.Store) ?? AuxBinding.Unbound;
        await ApplyPenSwitchBindingAsync(row.Kind, 0, AuxKeyBinding.MakeBinding(binding));
        RadialMenuOverlay.ReplaceLive(initial, binding);
        RefreshPenSwitchRows();
    }

    /// <summary>V36 item 57: Clear in the Eraser's menu puts the eraser back to erasing (its default), not to nothing.</summary>
    private async Task ClearPenEndAsync(PenSwitchRowViewModel row, PenPress press)
    {
        AppLog.Info($"{row.Kind}: Clear chosen in its menu (back to its default).");
        await ApplyPenSwitchBindingAsync(row.Kind, 0, PenSwitchBinding.MakeAdaptiveBinding(row.Kind));
        RefreshPenSwitchRows();
    }

    /// <summary>V35 #358: keep (or remove, null) the name shown for a pen button's press; any other change of that press removes it.</summary>
    private void SetPenPressName(int penButton, PenPress press, string? name) =>
        KeyNameStore.Set(KeyNameStore.ScopeOf(AuxKeyOffScope()), KeyNameStore.PenPressKey(penButton, (int)press), name);

    private AppActionList? Actions => AppActions.For(SelectedAppBundleId);

    /// <summary>V35 #358: Clear in a pen button's menu: the press does nothing (Long / Double press: no action, switch Off), as the
    /// editor's Clear does.</summary>
    private async Task ClearPenPressAsync(PenSwitchRowViewModel row, PenPress press)
    {
        var index = row.PenButtonIndex - 1;
        AppLog.Info($"Pen button {row.PenButtonIndex} ({press}): Clear chosen in its menu.");
        switch (press)
        {
            case PenPress.Main:
                var initial = AuxKeyBinding.ReadBinding(row.Store) ?? AuxBinding.Unbound;
                await ApplyPenSwitchBindingAsync(PenSwitchKind.PenButton, row.PenButtonIndex, null);
                RadialMenuOverlay.ReplaceLive(initial, AuxBinding.Unbound);
                break;
            case PenPress.Long:
                await ApplyBindingMutationAsync(b => PenLongPress.Write(b, index, AuxBinding.Unbound, on: false));
                break;
            case PenPress.Double:
                await ApplyBindingMutationAsync(b => PenDoublePress.Write(b, index, AuxBinding.Unbound, on: false));
                break;
            case PenPress.Triple:
                await ApplyBindingMutationAsync(b => PenTriplePress.Write(b, index, AuxBinding.Unbound, on: false));
                break;
        }
        SetPenPressName(row.PenButtonIndex, press, null);
        RefreshPenSwitchRows();
    }

    /// <summary>Where this table's Off pen buttons are kept (the same table as <see cref="AuxKeyOffScope"/>, its own key).</summary>
    private string PenButtonOffScope() => PenButtonOffScopeOf(AuxKeyOffScope());
    internal static string PenButtonOffScopeOf(string auxKeyOffScope) => "PenButtonOff" + auxKeyOffScope.Substring("AuxKeyOff".Length);

    /// <summary>V36 item 68 (the owner's test 24 Dec 2026: "Double press and Long press both have the menu to turn them on or off, but the
    /// single press buttons menu the On and Off dont work and is greyd out"): Turn off / Turn on for a pen button's own press. Off: the
    /// button's action leaves the table the driver gets (the press does nothing) and is kept aside; On puts it back. Stored as the
    /// ExpressKeys' Off keys are (AuxKeyOffStore), under PenButtonOff:{tablet}[...].</summary>
    private async Task SetPenMainOnAsync(PenSwitchRowViewModel row, bool on)
    {
        var scope = PenButtonOffScope();
        var off = AuxKeyOffStore.Load(scope);
        var initial = AuxKeyBinding.ReadBinding(row.Store) ?? AuxBinding.Unbound;
        using var restoring = RadialMenuShare.Restoring();
        var applied = await ApplyBindingMutationAsync(b =>
        {
            if (on) AuxKeyOffStore.TurnOn(b.PenButtons, off, row.PenButtonIndex);
            else AuxKeyOffStore.TurnOff(b.PenButtons, off, row.PenButtonIndex);
            AuxKeyOffStore.Save(scope, off);   // before the page refreshes from the new table
        });
        if (!on) RadialMenuOverlay.ReplaceLive(initial, AuxBinding.Unbound);
        AppLog.Info($"Pen button {row.PenButtonIndex}: single press turned {(on ? "On" : "Off")}{(applied ? ", applied and saved." : " NOT applied.")}");
        RefreshPenSwitchRows();
    }

    /// <summary>V35 #342b: the Long press switch. On with no action chosen yet opens Long press…; Off keeps the action.</summary>
    private async Task SetLongPressOnAsync(PenSwitchRowViewModel row, bool on)
    {
        var index = row.PenButtonIndex - 1;
        if (on && !PenLongPress.Read(WorkingBindings(), index).Action.IsBound) { await ChooseLongPressAsync(row); return; }
        var applied = await ApplyBindingMutationAsync(b => PenLongPress.SetOn(b, index, on));
        AppLog.Info($"Pen button {row.PenButtonIndex}: long press switch {(on ? "On" : "Off")}{(applied ? ", applied and saved." : " NOT applied.")}");
        RefreshPenSwitchRows();
    }

    /// <summary>V35 #342b: the Double press switch. On with no action chosen yet opens Double press…; Off keeps the action.</summary>
    private async Task SetDoublePressOnAsync(PenSwitchRowViewModel row, bool on)
    {
        var index = row.PenButtonIndex - 1;
        if (on && !PenDoublePress.Read(WorkingBindings(), index).IsBound) { await ChooseDoublePressAsync(row); return; }
        var applied = await ApplyBindingMutationAsync(b => PenDoublePress.SetOn(b, index, on));
        AppLog.Info($"Pen button {row.PenButtonIndex}: double press switch {(on ? "On" : "Off")}{(applied ? ", applied and saved." : " NOT applied.")}");
        RefreshPenSwitchRows();
    }

    private async Task SetTriplePressOnAsync(PenSwitchRowViewModel row, bool on)
    {
        var index = row.PenButtonIndex - 1;
        if (on && !PenTriplePress.Read(WorkingBindings(), index).IsBound) { await ChooseTriplePressAsync(row); return; }
        var applied = await ApplyBindingMutationAsync(b => PenTriplePress.SetOn(b, index, on));
        AppLog.Info($"Pen button {row.PenButtonIndex}: triple press switch {(on ? "On" : "Off")}{(applied ? ", applied and saved." : " NOT applied.")}");
        RefreshPenSwitchRows();
    }

    /// <summary>V35 #342b: the editor's "Keyboard settings…" asks the page to show its Keyboard tab (the view listens).</summary>
    public event Action? KeyboardSettingsRequested;
    private void OpenKeyboardSettingsRequested() => KeyboardSettingsRequested?.Invoke();

    private async Task ApplyPenSwitchBindingAsync(PenSwitchKind kind, int penButtonIndex, PluginSettingStore? store)
    {
        // V35 #358: a picked action's name goes with the old binding (before the page rebuilds its rows); a new pick sets it again after
        if (kind == PenSwitchKind.PenButton) SetPenPressName(penButtonIndex, PenPress.Main, null);
        bool mutated = false;
        var applied = await ApplyBindingMutationAsync(b =>
        {
            switch (kind)
            {
                case PenSwitchKind.Tip:
                    b.TipButton = store;
                    break;
                case PenSwitchKind.Eraser:
                    b.EraserButton = store;
                    break;
                case PenSwitchKind.PenButton:
                    if (penButtonIndex >= 1 && penButtonIndex <= b.PenButtons.Count)
                    {
                        // V35 #342b: an older "click, hold for the keyboard" button keeps its hold as Long press On = keyboard.
                        if (!HoldKeyboardBinding.Is(store)) PenLongPress.Normalize(b, penButtonIndex - 1);
                        // V36 item 68: an Off button only changes what is kept (the driver still gets nothing for it), as an Off ExpressKey
                        var penOffScope = PenButtonOffScope(); var penOff = AuxKeyOffStore.Load(penOffScope);
                        AuxKeyOffStore.SetBinding(b.PenButtons, penOff, penButtonIndex, store);
                        AuxKeyOffStore.Save(penOffScope, penOff);
                        mutated = true;
                    }
                    break;
                default:
                    mutated = true;
                    break;
            }
            if (kind != PenSwitchKind.PenButton) mutated = true;
        });
        var what = $"{kind}{(kind == PenSwitchKind.PenButton ? " " + penButtonIndex : "")} = {store?.Path ?? "nothing"}";
        if (!mutated)
            AppLog.Warn($"Pen binding NOT applied ({what}): this pen's table has only {WorkingBindings().PenButtons.Count} button(s).");
        else if (!applied)
            AppLog.Warn($"Pen binding NOT applied ({what}): see the preceding log line for why (page read-only, a newer edit took over, or the driver refused).");
        else
            AppLog.Info($"Pen binding applied ({what}) and sent to the driver / saved for the selected table.");
    }

    // ── ExpressKeys (auxiliary buttons): key bindings, enable-all toggle, clear-all ──────────────
    private string AuxEnabledKey => $"AuxEnabled:{_profile.Tablet}";
    private string AuxBackupKey => $"AuxBackup:{_profile.Tablet}";

    /// <summary>Master switch (per tablet, persisted): when off, the buttons do nothing — their
    /// bindings are stashed and empty ones are written to the driver, restored when toggled on.</summary>
    [ObservableProperty] private bool _auxButtonsEnabled = true;
    /// <summary>Show the enable-all toggle + clear-all button (only when the tablet has aux buttons
    /// and this host can edit).</summary>
    [ObservableProperty] private bool _showAuxControls;
    private bool _suppressAuxEnabledApply;

    private void LoadAuxEnabledState()
    {
        _suppressAuxEnabledApply = true;
        AuxButtonsEnabled = AppSettings.Get(AuxEnabledKey) != "false"; // default enabled
        _suppressAuxEnabledApply = false;
    }

    // ── TASKS #212: step-by-step button mapping ("Set up my buttons") ──

    /// <summary>Set by the page: shows the sheet and completes with the mapping to save (null = save nothing).</summary>
    public Func<KeyMappingViewModel, Task<KeyOrderMap?>>? ShowKeyMapping { get; set; }

    // Not null while the sheet is open: the driver's key reports go to it.
    private KeyMappingViewModel? _keyMapping;

    /// <summary>True while the "Set up my buttons" sheet is open.</summary>
    public bool IsKeyMappingOpen => _keyMapping != null;

    // Set while the sheet has the keys turned off, so that an app that stopped in the middle turns them on again.
    private string KeyMapSuspendKey => $"KeyMapSuspended:{_profile.Tablet}";

    [RelayCommand]
    private Task SetUpMyButtons() => RunKeyMappingAsync();

    /// <summary>
    /// Opens the sheet, and saves what it returns for this tablet model. While it is open the keys do not do their
    /// actions (team vote 23 Nov 2026): they are turned off the way the "All buttons" switch does it, their settings
    /// kept, and turned on again when the sheet closes - only if they were on before. Returns true when a mapping was saved.
    /// </summary>
    internal async Task<bool> RunKeyMappingAsync()
    {
        if (_keyMapping != null || ShowKeyMapping == null || AuxButtons.Count == 0) return false;
        var groups = KeyOrderStore.Load(_profile.Tablet)?.Groups;
        bool turned = Intuos4Oled.IsUpsideDown(_profile.AbsoluteModeSettings?.Tablet?.Rotation ?? 0);
        // Part 5: Wacom's own functions are offered only where they can be set: the keys are on and the page shows
        // All's own table (not an application's or an extra pen's).
        bool canSet = AuxButtonsEnabled && _applyAction != null && AuxScopeIsAll();
        var factory = canSet ? WacomFactoryKeys.For(_profile.Tablet, AuxButtons.Count, TouchTrackpad.Wanted(_profile)) : null;
        var sheet = new KeyMappingViewModel(AuxButtons.Count, groups, turned,
            KeyLayouts.For(_profile.Tablet, AuxButtons.Count), MappingChecks(turned), factory);
        bool turnedOff = AuxButtonsEnabled && _applyAction != null;
        _keyMapping = sheet;
        bool saved = false;
        try
        {
            if (turnedOff)
            {
                AppSettings.Set(KeyMapSuspendKey, "true");
                await SetAllButtonsAsync(false);
            }
            if (await ShowKeyMapping(sheet) is { HasAny: true } map)
            {
                KeyOrderStore.Save(_profile.Tablet, map);
                saved = true;
            }
        }
        finally
        {
            _keyMapping = null;
            if (turnedOff)
            {
                await SetAllButtonsAsync(true);
                AppSettings.Remove(KeyMapSuspendKey);
            }
            else RebuildAuxButtonsFromWorking();   // SetAllButtonsAsync rebuilds the list itself
        }
        if (saved && canSet && sheet.UseWacomFunctions) await ApplyWacomFunctionsAsync(sheet.WacomPlan);
        return saved;
    }

    // ── TASKS #212 part 6: the offer for a tablet the app has not mapped yet ──

    // Set once the question was asked for this tablet model, whatever the answer.
    private string KeyMapOfferedKey => $"KeyMapOffered:{_profile.Tablet}";

    /// <summary>Set by the page: asks "Set up your tablet's buttons?" and completes with true for "Set up now".</summary>
    public Func<Task<bool>>? AskSetUpButtons { get; set; }

    /// <summary>
    /// True when the offer is due: the tablet is connected and has ExpressKeys, nobody has mapped this model yet, the
    /// question was never asked for it, the page can change settings, and the app's window is in front. Asked once per
    /// tablet model; "Set up my buttons" on the ExpressKeys page stays there for any later time.
    /// </summary>
    internal bool ShouldOfferKeyMapping() =>
        IsTabletDetected && _applyAction != null && ShowKeyMapping != null && AskSetUpButtons != null
        && _keyMapping == null && AuxButtons.Count > 0 && IsAppInFront()
        && !KeyOrderStore.Has(_profile.Tablet) && AppSettings.Get(KeyMapOfferedKey) != "true";

    private bool _offeringKeyMapping;

    /// <summary>Asks the question when it is due and, on "Set up now", opens the sheet. True when a mapping was saved.</summary>
    internal async Task<bool> OfferKeyMappingAsync()
    {
        if (_offeringKeyMapping || !ShouldOfferKeyMapping()) return false;
        _offeringKeyMapping = true;
        try
        {
            // V32 (TASKS #257 b1): marked as asked only once the question has really been answered. Marked before it was
            // shown, a question that never appeared (the app quit, the sheet failed) meant the user was never asked.
            bool setUpNow;
            try { setUpNow = await AskSetUpButtons!(); }
            catch (Exception ex)
            {
                AppLog.Warn("The 'Set up your buttons?' question could not be shown; it will be asked again.", ex);
                return false;
            }
            AppSettings.Set(KeyMapOfferedKey, "true");
            if (!setUpNow) return false;
            return await RunKeyMappingAsync();
        }
        finally { _offeringKeyMapping = false; }
    }

    /// <summary>TASKS #212 part 5: "Give the keys Wacom's own functions" - each driver key (from 0) in
    /// <paramref name="plan"/> gets its factory function, in one change; every other key keeps what it does. An Off key
    /// keeps the new function aside, as when it is edited. True when the change was made.</summary>
    internal async Task<bool> ApplyWacomFunctionsAsync(System.Collections.Generic.IReadOnlyDictionary<int, FactoryFunction> plan)
    {
        if (plan.Count == 0 || !AuxButtonsEnabled || _applyAction == null || !AuxScopeIsAll()) return false;
        var scope = AuxKeyOffScope();
        var off = AuxKeyOffStore.Load(scope);
        var ok = await ApplyBindingMutationAsync(b =>
        {
            foreach (var (key, function) in plan)
                if (WacomFactoryKeys.Binding(function) is { } binding)
                    AuxKeyOffStore.SetBinding(b.AuxButtons, off, key + 1, AuxKeyBinding.MakeBinding(binding));   // SetBinding counts from 1
            AuxKeyOffStore.Save(scope, off);
        });
        RebuildAuxButtonsFromWorking();
        return ok;
    }

    /// <summary>TASKS #212 part 4: the checks after the keys - each ring or strip the page shows, then finger touch on a
    /// tablet whose configuration has touch. Turned round with two strips, "Left" / "Right" would be wrong as held,
    /// so they are numbered instead.</summary>
    internal List<ControlCheck> MappingChecks(bool turned)
    {
        var wheels = Wheels.Select(w => (w.IsStrip,
            turned && w.IsStrip && Wheels.Count > 1
                ? Localizer.Te("tablet.strip.n", "Touch Strip {number}").Replace("{number}", (w.WheelIndex + 1).ToString(), StringComparison.Ordinal)
                : w.Title));
        bool touch = HasTouchForMapping ?? (_deviceData != null
            && TabletAboutInfo.From(_deviceData.TabletsWithRemembered, TabletName)?.HasTouch == true);
        return ControlCheck.For(wheels, touch, Localizer.Te("keymap.touch_title", "Touch"), turned);
    }

    /// <summary>For tests: whether the tablet has finger touch (null = read it from the tablet's configuration).</summary>
    internal bool? HasTouchForMapping { get; set; }

    private async Task SetAllButtonsAsync(bool on)
    {
        _suppressAuxEnabledApply = true;
        AuxButtonsEnabled = on;
        _suppressAuxEnabledApply = false;
        await SetAuxButtonsEnabledAsync(on);
    }

    /// <summary>The app stopped while the sheet had the keys turned off (a crash, a forced quit): they were not turned
    /// off by the user, so they are turned on again. True when that was needed.</summary>
    internal async Task<bool> RestoreKeysAfterBrokenMappingAsync()
    {
        if (AppSettings.Get(KeyMapSuspendKey) != "true") return false;
        AppSettings.Remove(KeyMapSuspendKey);
        if (_applyAction == null || AuxButtonsEnabled) return false;
        await SetAllButtonsAsync(true);
        return true;
    }

    /// <summary>The aux stores to display: the live profile when enabled, else the stash (so a
    /// suspended set is still visible) falling back to the profile.</summary>
    private PluginSettingStoreCollection EffectiveAuxStores()
    {
        // The stash is All's own table; an application's (or extra pen's) table is never emptied by the switch
        // (the driver just gets nothing from it while All buttons is Off), so it is shown as it is.
        if (!AuxButtonsEnabled && AuxScopeIsAll())
        {
            var backup = AppSettings.Get(AuxBackupKey);
            if (!string.IsNullOrEmpty(backup))
            {
                try
                {
                    var restored = JsonConvert.DeserializeObject<PluginSettingStoreCollection>(backup);
                    if (restored != null) return restored;
                }
                catch { /* corrupt stash — fall back to the live (empty) profile */ }
            }
        }
        return WorkingBindings().AuxButtons;
    }

    private async Task ApplyAuxBindingAsync(int buttonIndex, AuxBinding binding)
    {
        if (!AuxButtonsEnabled) return; // editing is locked while suspended
        // V33 #267 step 5: a dial's toggle key is that dial's centre button: what it does is written with the dial's modes, so the
        // dial never goes on stepping modes nobody can switch (or the other way round).
        if (DialOfKey(buttonIndex - 1) is int dial && AuxKeyOffStore.IsOn(AuxKeyOffStore.Load(AuxKeyOffScope()), buttonIndex))
        {
            var centre = binding.Kind == AuxKind.DialToggle ? RingCentre.Next : new RingCentre(false, binding);
            var modes = RingModeBinding.LoadLayout(WheelForModes(WorkingBindings(), WorkingBindings().WheelBindings, dial), SavedRingModes(dial));
            AppLog.Info($"ExpressKey {buttonIndex}: it toggles {(IsStripTablet ? "Touch Strip" : "Dial")} {dial + 1}, so it is written with its modes.");
            await SetRingCentreAsync(dial, centre, modes);
            RefreshWheels();
            return;
        }
        var store = AuxKeyBinding.MakeBinding(binding); // null = unbound
        var scope = AuxKeyOffScope();
        var off = AuxKeyOffStore.Load(scope);
        await ApplyBindingMutationAsync(b =>
        {
            // An Off key keeps the new binding aside (the driver still gets nothing for it).
            AuxKeyOffStore.SetBinding(b.AuxButtons, off, buttonIndex, store);
            AuxKeyOffStore.Save(scope, off);
        });
    }

    // ── TASKS #28: each ExpressKey's own On/Off (see AuxKeyOffStore for how it is stored) ──────────

    /// <summary>The table the ExpressKeys page shows is All's own (not an application's or an extra pen's).</summary>
    private bool AuxScopeIsAll() => AuxKeyOffScope() == AuxKeyOffStore.ScopeKey(_profile.Tablet ?? "");

    /// <summary>Where this table's Off keys are kept: the same table <see cref="WorkingBindings"/> picks.</summary>
    private string AuxKeyOffScope()
    {
        var tablet = _profile.Tablet ?? "";
        if (!string.IsNullOrEmpty(SelectedPenKey) && PerPenStore.Find(tablet, SelectedPenKey) != null)
            return AuxKeyOffStore.ScopeKey(tablet, penKey: SelectedPenKey);
        if (!string.IsNullOrEmpty(SelectedAppBundleId) && PerAppBindingStore.Find(tablet, SelectedAppBundleId!) != null)
            return AuxKeyOffStore.ScopeKey(tablet, appBundleId: SelectedAppBundleId);
        return AuxKeyOffStore.ScopeKey(tablet);
    }

    /// <summary>V33 #286: keep the user's own name for ExpressKey <paramref name="button"/> (1-based) in the table on screen.
    /// Names live only in the app's settings; the driver never needs them.</summary>
    internal Task<string?> SetAuxKeyNameAsync(int button, string? name)
    {
        var kept = KeyNameStore.Set(KeyNameStore.ScopeOf(AuxKeyOffScope()), button, name);
        AppLog.Info(kept == null ? $"Key {button}: name removed." : $"Key {button}: named \"{kept}\".");
        return Task.FromResult(kept);
    }

    private async Task SetAuxKeyOnAsync(int buttonIndex, bool on)
    {
        if (!AuxButtonsEnabled) return; // greyed in the menu; Turn on All buttons first
        var scope = AuxKeyOffScope();
        var off = AuxKeyOffStore.Load(scope);
        using var restoring = RadialMenuShare.Restoring();   // #170 review: a key's kept radial menu gets the tablet's menu
        await ApplyBindingMutationAsync(b =>
        {
            if (on) AuxKeyOffStore.TurnOn(b.AuxButtons, off, buttonIndex);
            else AuxKeyOffStore.TurnOff(b.AuxButtons, off, buttonIndex);
            AuxKeyOffStore.Save(scope, off);   // before the page refreshes from the new table
        });
    }

    // ── Wheel tab: rotation bindings (CW/CCW), wheel buttons, thresholds, live flash ──
    // Reuses the ExpressKeys ButtonBinding editor — each rotation/button is a single OTD
    // PluginSettingStore, exactly what AuxKeyBinding.Read/MakeBinding handle.
    private string WheelEnabledKey => $"WheelEnabled:{_profile.Tablet}";
    private string WheelBackupKey => $"WheelBackup:{_profile.Tablet}";

    [ObservableProperty] private List<WheelEditor> _wheels = new();
    public bool HasWheels => Wheels.Count > 0;
    public bool NoWheels => Wheels.Count == 0;
    public bool ShowWheelControls => Wheels.Count > 0 && _applyAction != null;

    /// <summary>Master enable for all wheel bindings (stash/restore, like ExpressKeys).</summary>
    [ObservableProperty] private bool _wheelEnabled = true;
    private bool _suppressWheelEnabledApply;

    /// <summary>TASKS #29 (Digital Groceries, 10 Nov 2026): the main switch's label follows the tablet, in Wacom's words and
    /// capitals: "Touch Ring" (one ring, Intuos4 PTK-440), "Touch Rings" (two, Cintiq 24HD), "Touch Strip" /
    /// "Touch Strips" for the tablets with touch strips (Intuos3, Cintiq 21UX/22HD). Never "wheel".</summary>
    public bool HasSeveralRings => Wheels.Count > 1;
    /// <summary>V33 #267: the switch between the rings / dials / strips (one button each) shows only when there are two or more.</summary>
    public bool ShowWheelSwitch => Wheels.Count > 1;
    private int _shownWheel;
    public bool WheelsAreStrips => Wheels.Count > 0 && Wheels[0].IsStrip;
    public string WheelEnableLabel => WheelsAreDials   // V33 #267: the 2025 Intuos Pro's dials
        ? (HasSeveralRings ? Localizer.Te("tablet.dial.enable_all", "Dials") : Localizer.Te("tablet.tab.dial", "Dial"))
        : WheelsAreStrips
        ? (HasSeveralRings ? Localizer.Te("tablet.strip.enable_all", "Touch Strips") : Localizer.Te("tablet.strip.enable", "Touch Strip"))
        : (HasSeveralRings ? Localizer.Te("tablet.ring.enable_all", "Touch Rings") : Localizer.Te("tablet.ring.enable", "Touch Ring"));

    /// <summary>V33 #273 (Digital Groceries, 2 Dec 2026: "let is show as Touch Ring on models with touch ring and as Dial on models with
    /// rocked dials", and "if the tablet has touch strips ... the app has to show touch strips in the GUI and on the tab"): the tab is
    /// named after the part the tablet really has.</summary>
    public bool WheelsAreDials => Wheels.Count > 0 && _deviceData != null
        && TabletAboutInfo.From(_deviceData.TabletsWithRemembered, TabletName)?.WheelsAreDials == true;
    public string WheelsTabLabel => WheelsAreDials ? Localizer.Te("tablet.tab.dial", "Dial")
        : WheelsAreStrips ? Localizer.Te("tablet.strip.one", "Touch Strip")
        : Localizer.Te("tablet.tab.touch_ring", "Touch Ring");

    /// <summary>V33 (Digital Groceries 2 Dec 2026): the first line inside the ExpressKeys frame.</summary>
    public string ExpressKeysFrameHint => Localizer.Te("tablet.expresskeys.frame_hint", "Click a button to choose what it does");

    /// <summary>V33 #267 / #273: the About box names the part the tablet has (Touch Ring, Dial or Touch Strip).</summary>
    public string WheelAboutTitle => WheelsAreStrips
        ? (HasSeveralRings ? Localizer.Te("tablet.strip.about_many", "About the Touch Strips") : Localizer.Te("tablet.strip.about", "About the Touch Strip"))
        : WheelsAreDials
        ? (HasSeveralRings ? Localizer.Te("tablet.dial.about_many", "About the Dials") : Localizer.Te("tablet.dial.about", "About the Dial"))
        : Localizer.Te("tablet.ring.about", "About the Touch Ring");

    public string WheelAboutTurnsText => WheelsAreStrips
        ? Localizer.Te("tablet.strip.about_turns", "Sliding up and sliding down can do different things.")
        : WheelsAreDials
        ? Localizer.Te("tablet.dial.about_turns", "Clockwise and anticlockwise turns can do different things. The ExpressKey next to each dial switches its modes.")
        : Localizer.Te("tablet.ring.about_turns", "Clockwise and anticlockwise turns can do different things. So can the centre button.");

    public string WheelAboutCheckText => WheelsAreStrips
        ? Localizer.Te("tablet.strip.about_check", "When you slide a finger on the strip, the page shows it, so you can check that it works.")
        : WheelsAreDials
        ? Localizer.Te("tablet.dial.about_check", "When you turn the dial, the page shows which way it turned, so you can check that it works.")
        : Localizer.Te("tablet.ring.about_dial", "The ring picture on screen moves when you touch the ring, so you can check that it works.");

    /// <summary>The About line that says how to pause the ring(s) or strip(s), worded for the same label.</summary>
    public string WheelAboutEnableText => WheelsAreDials
        ? (HasSeveralRings
            ? Localizer.Te("tablet.dial.about_enable_all", "Turn Dials Off to pause every dial, or use each dial's own On/Off. Your settings are kept.")
            : Localizer.Te("tablet.dial.about_enable", "Turn Dial Off to pause the dial. Your settings are kept."))
        : WheelsAreStrips
        ? (HasSeveralRings
            ? Localizer.Te("tablet.strip.about_enable_all", "Turn Touch Strips Off to pause every strip, or use each strip's own On/Off. Your settings are kept.")
            : Localizer.Te("tablet.strip.about_enable", "Turn Touch Strip Off to pause the strip. Your settings are kept."))
        : (HasSeveralRings
            ? Localizer.Te("tablet.ring.about_enable_all", "Turn Touch Rings Off to pause every ring, or use each ring's own On/Off. Your settings are kept.")
            : Localizer.Te("tablet.ring.about_enable", "Turn Touch Ring Off to pause the ring. Your settings are kept."));

    partial void OnWheelsChanged(List<WheelEditor> value)
    {
        // V33 #267: with two or more rings, dials or strips one card shows at a time; keep the one that was shown, else the first.
        if (value is { Count: > 1 })
        {
            int keep = System.Math.Clamp(_shownWheel, 0, value.Count - 1);
            for (int i = 0; i < value.Count; i++) value[i].IsShown = i == keep;
            foreach (var w in value) w.PropertyChanged += (o, e) =>
            {
                if (e.PropertyName == nameof(WheelEditor.IsShown) && o is WheelEditor we && we.IsShown) _shownWheel = we.WheelIndex;
            };
        }
        OnPropertyChanged(nameof(ShowWheelSwitch));
        OnPropertyChanged(nameof(HasSeveralRings));
        OnPropertyChanged(nameof(WheelsAreStrips));
        OnPropertyChanged(nameof(WheelsAreDials));
        OnPropertyChanged(nameof(WheelsTabLabel));
        OnPropertyChanged(nameof(WheelEnableLabel));
        OnPropertyChanged(nameof(WheelAboutEnableText));
        OnPropertyChanged(nameof(WheelAboutTitle));
        OnPropertyChanged(nameof(WheelAboutTurnsText));
        OnPropertyChanged(nameof(WheelAboutCheckText));
        OnPropertyChanged(nameof(HasWheels));
        OnPropertyChanged(nameof(NoWheels));
        OnPropertyChanged(nameof(ShowWheelControls));
    }

    /// <summary>#38: re-read the app's own switches after Restore factory settings or Revert to default changed
    /// them behind the page (All buttons, Touch Ring, the pen switches' saved copies).</summary>
    public void ReloadAppState()
    {
        LoadAuxEnabledState();
        LoadWheelEnabledState();
    }

    private void LoadWheelEnabledState()
    {
        _suppressWheelEnabledApply = true;
        WheelEnabled = AppSettings.Get(WheelEnabledKey) != "false";
        _suppressWheelEnabledApply = false;
    }

    /// <summary>V33 #267 step 5: this tablet's wheels are dials (the 2025 Intuos Pro).</summary>
    private bool IsDialTablet => _deviceData != null && TabletAboutInfo.From(_deviceData.TabletsWithRemembered, TabletName)?.WheelsAreDials == true;

    /// <summary>V33 #273: this tablet's wheels are Touch Strips.</summary>
    private bool IsStripTablet => _deviceData != null && TabletAboutInfo.From(_deviceData.TabletsWithRemembered, TabletName)?.WheelsAreTouchStrips == true;

    /// <summary>V33 #267 step 5 / #273: the ExpressKey that switches wheel <paramref name="wheelIndex"/>'s modes, standing in for a ring's centre
    /// button: a dial's is fixed (<see cref="DialToggle.KeyFor"/>); a strip's is the key the user chose (<see cref="DialToggle.FindKey"/>), or -1
    /// while none is chosen (the strip then uses mode 1). Null for a ring, which has its own centre button.</summary>
    private int? DialKey(BindingSettings b, int wheelIndex) =>
        IsDialTablet ? DialToggle.KeyFor(wheelIndex, b.AuxButtons.Count)
        : IsStripTablet ? DialToggle.FindKey(b, wheelIndex) ?? -1
        : null;

    /// <summary>V33 #267 step 5 / #273: the dial or strip (0-based) whose modes ExpressKey <paramref name="keyIndex"/> (0-based) toggles, or null.
    /// Only for All's table of the main pen, where the modes are written.</summary>
    internal int? DialOfKey(int keyIndex)
    {
        if ((!IsDialTablet && !IsStripTablet) || !string.IsNullOrEmpty(SelectedPenKey) || !string.IsNullOrEmpty(SelectedAppBundleId)) return null;
        var b = WorkingBindings();
        for (int w = 0; w < b.WheelBindings.Count; w++)
            if (DialKey(b, w) == keyIndex) return w;
        return null;
    }

    /// <summary>V33 #267 step 5 / #273: what the toggle key of wheel <paramref name="wheel"/> is called on the ExpressKeys page.</summary>
    private AuxBinding ToggleOf(int wheel) =>
        IsStripTablet ? AuxBinding.StripToggle(wheel, WorkingBindings().WheelBindings.Count) : AuxBinding.DialToggle(wheel);

    /// <summary>V33 #267 step 5: a wheel as the ring-mode code reads it - for a dial or strip, with its toggle key as its centre button.</summary>
    private WheelBindingSettings WheelForModes(BindingSettings b, List<WheelBindingSettings> wheels, int wheelIndex) =>
        // An application's (or extra pen's) table is read back from its store on every call, so its wheel list is a new
        // object each time and is never the same reference as the list RefreshWheels took a moment earlier. Comparing
        // references therefore skipped the dial view for every per-app table, and the Dial tab showed the raw
        // RingModeTurnBinding rows instead of the four modes. The reference check only has to keep the view off the
        // stashed wheel list shown while the wheels are Off, and that stash is used only while WheelEnabled is false.
        DialKey(b, wheelIndex) is int k && (WheelEnabled || ReferenceEquals(wheels, b.WheelBindings)) ? DialToggle.View(b, wheelIndex, k) : wheels[wheelIndex];

    /// <summary>V33 #273: the strip page's key menu: "No key", then "ExpressKey 1 - Ctrl + Z" ... with what each key does now, so nobody
    /// replaces a key's job without seeing it.</summary>
    private List<string> StripKeyChoices(int wheelIndex)
    {
        var b = WorkingBindings();
        var list = new List<string> { Localizer.Te("tablet.strip.no_key", "No key") };
        for (int i = 0; i < b.AuxButtons.Count; i++)
        {
            var store = b.AuxButtons[i];
            string now = store?.Path == RingModeBinding.NextTypeName ? AuxKeyBinding.Describe(ToggleOf(RingModeBinding.WheelOf(store)))
                : AuxKeyBinding.ReadBinding(store) is { } a ? AuxKeyBinding.Describe(a) : GetBindingName(store);
            list.Add($"{Localizer.Tf("tablet.key.n", ("number", i + 1))} - {now}");
        }
        return list;
    }

    /// <summary>V33 #273: make ExpressKey <paramref name="key"/> (0-based; null: none) the one that switches strip <paramref name="wheelIndex"/>'s
    /// modes. The key's old job is replaced.</summary>
    internal async Task<bool> SetStripKeyAsync(int wheelIndex, int? key)
    {
        if (!WheelEnabled || !AuxButtonsEnabled) return false;
        var working = WorkingBindings();
        if (wheelIndex < 0 || wheelIndex >= working.WheelBindings.Count) return false;
        var modes = RingModeBinding.LoadLayout(WheelForModes(working, working.WheelBindings, wheelIndex), SavedRingModes(wheelIndex));
        AppSettings.Set(RingModesKey(wheelIndex), RingModeBinding.Serialize(modes));
        bool written = false;
        var applied = await ApplyRingBindingsAsync(b => written = DialToggle.SetKey(b, wheelIndex, key, modes));
        AppLog.Info($"Touch Strip {wheelIndex + 1}: modes now switch with " + (key is int k ? $"ExpressKey {k + 1}" : "no key")
                    + (applied && written ? "." : " (NOT applied)."));
        RefreshWheels();
        RebuildAuxButtonsFromWorking();
        return applied && written;
    }

    /// <summary>Live wheel bindings, or the stashed set while wheels are suspended (so the greyed
    /// editor still shows what will come back).</summary>
    private List<WheelBindingSettings> EffectiveWheelBindings()
    {
        if (!WheelEnabled)
        {
            var backup = AppSettings.Get(WheelBackupKey);
            if (!string.IsNullOrEmpty(backup))
            {
                try
                {
                    var restored = JsonConvert.DeserializeObject<List<WheelBindingSettings>>(backup);
                    if (restored != null) return restored;
                }
                catch { /* corrupt stash — fall through to live */ }
            }
        }
        return WorkingBindings().WheelBindings;
    }

    private void RefreshWheels()
    {
        var wheels = EffectiveWheelBindings();
        var canEdit = _applyAction != null && WheelEnabled;
        var list = new List<WheelEditor>();
        var stepSync = new List<(int Wheel, List<RingMode> Modes)>();
        var plainMoves = new List<(int Wheel, RingMode ModeOne, RingCentre Centre)>();
        var unsetRings = new List<int>();   // V29 #190
        bool multi = wheels.Count > 1;
        // Version 16: Intuos3 and the older Cintiqs report their touch strips as wheels; label them Up / Down.
        bool strips = _deviceData != null && TabletAboutInfo.From(_deviceData.TabletsWithRemembered, TabletName)?.WheelsAreTouchStrips == true;
        bool dials = _deviceData != null && TabletAboutInfo.From(_deviceData.TabletsWithRemembered, TabletName)?.WheelsAreDials == true;   // V33 #267
        // TASKS #29: an Off ring is empty in the profile; show the settings kept for it, greyed.
        var offRings = WheelOffStore.Load(_profile.Tablet ?? "");
        var allCanEdit = canEdit;
        for (int w = 0; w < wheels.Count; w++)
        {
            int wi = w;
            bool ringOn = !offRings.ContainsKey(wi + 1);
            var ws = ringOn ? wheels[w] : offRings[wi + 1];
            canEdit = allCanEdit && ringOn;
            // V33 #267 step 5: a dial is read as a ring whose centre button is its toggle ExpressKey (DialToggle).
            // V33 #273: a strip too, with the key the user chose (-1: none yet).
            int? dialKey = (dials || strips) && ringOn ? DialKey(WorkingBindings(), wi) : null;
            if (dialKey != null) ws = WheelForModes(WorkingBindings(), wheels, wi);
            // Version 16 BETA 2: "Clockwise" is OTD's ClockwiseRotation. OTD fires it for a rising ring position,
            // which is a clockwise turn on Wacom rings (Digital Groceries' PTK-440: the readout and every ring mode in
            // Photoshop, Affinity and PhotoCraft showed it; the Intuos Pro 2017 ring, which counts the other way,
            // is mirrored by its report parser since Version 16). Up to Version 16 BETA 1 the rows were swapped,
            // after upstream OpenTabletArtist's Intuos Pro, so every ring mode ran backwards. Plain keys set
            // then stay where they were in the driver (they keep doing what they did) and now show under the
            // direction they really fire on; ring modes are rewritten (RingModeBinding.IsLegacy).
            // A strip's position counts from the top down, so finger-up is a falling position: OTD's
            // CounterClockwiseRotation (see WheelEditor.IsStrip).
            var cw = strips
                ? MakeWheelRow(wi, Localizer.Te("tablet.strip.up", "Up"), ws.CounterClockwiseRotation, canEdit,
                    (_, b) => ApplyWheelRotationAsync(wi, false, b))
                : MakeWheelRow(wi, Localizer.Te("tablet.ring.clockwise", "Clockwise"), ws.ClockwiseRotation, canEdit,   // V29 #120
                    (_, b) => ApplyWheelRotationAsync(wi, true, b));
            var ccw = strips
                ? MakeWheelRow(wi, Localizer.Te("tablet.strip.down", "Down"), ws.ClockwiseRotation, canEdit,
                    (_, b) => ApplyWheelRotationAsync(wi, true, b))
                : MakeWheelRow(wi, Localizer.Te("tablet.ring.anticlockwise", "Anticlockwise"), ws.CounterClockwiseRotation, canEdit,
                    (_, b) => ApplyWheelRotationAsync(wi, false, b));
            var buttons = new List<ButtonBinding>();
            for (int b = 0; dialKey == null && b < ws.WheelButtons.Count; b++)   // V33 #267: a dial's key is on the ExpressKeys page
            {
                int bi = b;
                var label = ws.WheelButtons.Count > 1 ? Localizer.Tf("tablet.pen.button_n", ("number", b + 1))
                    : Localizer.Te("tablet.ring.centre", "Centre button");   // V29 #120: Wacom's name, in the app's language (was "Wheel button")
                buttons.Add(MakeWheelRow(wi, label, ws.WheelButtons[b], canEdit,
                    (_, bind) => ApplyWheelButtonAsync(wi, bi, bind)));
            }
            // Wacom-style ring modes (needs the ring button to switch them).
            // V29 #158 (Digital Groceries 20 Nov: one switch, one menu): a ring is always shown as its modes, with the centre button's own menu.
            // A ring still set up with plain rows moves into mode 1 once (same keys, same pace, centre unchanged); one whose
            // plain rows hold something a mode can't send keeps them.
            bool hasCentre = ws.WheelButtons.Count > 0;
            bool modesLayout = hasCentre && RingModeBinding.IsModesLayout(ws);   // V33 #273: strips too
            if (hasCentre && !modesLayout && canEdit && string.IsNullOrEmpty(SelectedPenKey)
                && !RingDowngrade.IsPrepared(_profile.Tablet) && RingModeBinding.TryPlainAsMode(ws, out var modeOne)
                && _ringPlainMoveTried.Add($"{_profile.Tablet}:{SelectedAppBundleId}:{wi}"))
                plainMoves.Add((wi, modeOne, RingModeBinding.ReadCentre(ws)));
            // V29 #190 (agent K's PTH-460, 23 Nov: "the centre button does nothing"; his settings file showed a ring with nothing
            // on its turns or its centre button and no saved modes): the four factory modes are written only by Restore factory
            // settings, so a ring nobody ever set up did nothing. Give it the factory modes once, with the centre button
            // switching them. Only the All table of the main pen, a ring that is On, and never over modes the user saved.
            if (!strips && hasCentre && canEdit && string.IsNullOrEmpty(SelectedPenKey) && string.IsNullOrEmpty(SelectedAppBundleId)
                && !RingDowngrade.IsPrepared(_profile.Tablet) && RingModeBinding.IsUnsetRing(ws)
                && string.IsNullOrEmpty(SavedRingModes(wi))
                && _ringFactoryTried.Add($"{_profile.Tablet}:{wi}"))
                unsetRings.Add(wi);
            var modes = modesLayout ? RingModeBinding.LoadLayout(ws, SavedRingModes(wi))
                : RingModeBinding.Load(ws, SavedRingModes(wi),
                    AuxKeyBinding.ReadCombo(ws.ClockwiseRotation), AuxKeyBinding.ReadCombo(ws.CounterClockwiseRotation));
            var ringModes = new RingModesEditor(wi, modes, modesLayout,
                hasRingButton: hasCentre, canEdit: canEdit, editBinding: _editBinding,
                setOn: null,
                changed: canEdit ? m => RingModesChangedAsync(wi, m) : null,
                centre: RingModeBinding.ReadCentre(ws),
                setCentre: canEdit ? (c, m) => SetRingCentreAsync(wi, c, m) : null,
                strip: strips)
            {
                CentreName = dialKey is int dk && dk >= 0 ? Localizer.Tf("tablet.key.n", ("number", dk + 1)) : null,   // V33 #267
                Actions = AppActions.For(SelectedAppBundleId),   // V33 #303
                // V33 #303, rest: the centre button's own name, kept with the ExpressKeys' names of the table on screen.
                CentreCustomName = KeyNameStore.Load(KeyNameStore.ScopeOf(AuxKeyOffScope())).GetValueOrDefault(KeyNameStore.RingCentreKey(wi)),
                ApplyCentreName = canEdit ? n => SetAuxKeyNameAsync(KeyNameStore.RingCentreKey(wi), n) : null,
                DialClickDegrees = (dials || strips) && TabletAboutInfo.From(_deviceData!.TabletsWithRemembered, TabletName)?.WheelStepCount is int dc and > 0
                    ? 360.0 / dc : null,
                // V33 #273: a strip's mode key is chosen from every ExpressKey, each with what it does now.
                ToggleKeyChoices = strips && dialKey != null ? StripKeyChoices(wi) : null,
                InitialToggleKeyIndex = strips && dialKey is int sk && sk >= 0 ? sk + 1 : 0,
                SetToggleKey = strips && canEdit ? k => SetStripKeyAsync(wi, k) : null,
            };
            // Build H: a ring set up by an earlier build has no per-mode steps in the profile yet; write them
            // once so the steps shown are the ones in effect (latched, so it can't loop).
            // Version 16 BETA 2: bindings from BETA 1 or earlier (reversed directions) are rewritten too, every time
            // they show up (e.g. after Revert to saved before Save); a rewritten wheel is no longer legacy, so this
            // can't loop. Not for an extra pen's table (its wheels are an unused copy).
            if (canEdit && RingModeBinding.IsActive(ws) && RingModeBinding.CentreIsNext(ws) && string.IsNullOrEmpty(SelectedPenKey)
                && !RingDowngrade.IsPrepared(_profile.Tablet)
                && (RingModeBinding.IsLegacy(ws)
                    || ((!RingModeBinding.SameSteps(RingModeBinding.ActiveModes(modes), RingModeBinding.Read(ws))
                         || !RingModeBinding.SameKeys(RingModeBinding.ActiveModes(modes), RingModeBinding.Read(ws)))   // build K migration
                        && _ringStepSyncTried.Add($"{_profile.Tablet}:{SelectedAppBundleId}:{wi}"))))
                stepSync.Add((wi, modes));
            var editor = new WheelEditor(
                wheelIndex: wi,
                title: strips ? StripTitle(w, wheels.Count) : dials ? DialTitle(w, wheels.Count) : RingTitle(w, wheels.Count),
                showTitle: multi || strips,
                clockwise: cw, counterClockwise: ccw, buttons: buttons,
                clockwiseThreshold: strips ? ws.CounterClockwiseActivationThreshold : ws.ClockwiseActivationThreshold,
                counterClockwiseThreshold: strips ? ws.ClockwiseActivationThreshold : ws.CounterClockwiseActivationThreshold,
                stepSizeDegrees: ws.StepSize,
                applyThreshold: canEdit ? ApplyWheelThresholdAsync : null, isStrip: strips,
                isOn: ringOn, setOn: _applyAction != null ? on => SetRingOnAsync(wi, on) : null)
            {
                RingModes = ringModes,
                IsDial = dials,   // V33 #267
                ShowOnOff = multi && _applyAction != null,
                CanToggleOn = WheelEnabled,
                OnOffTip = WheelEnabled ? ""
                    : strips ? Localizer.Te("tablet.strip.needs_all", "Turn on Touch Strips first")
                    : Localizer.Te("tablet.ring.needs_all", "Turn on Touch Rings first"),
            };
            // V30 #200 B3: turning a ring or strip direction that has nothing on it jumps to its row.
            editor.RowUsed += row => NoticeUnsetUse(row,
                $"wheel:{wi}:{(ReferenceEquals(row, editor.Clockwise) ? "cw" : "ccw")}", TabletDetailTab.Wheels);
            list.Add(editor);
                ringModes?.RefreshFromStateFile();
        }
        Wheels = list;
        foreach (var (wi, modes) in stepSync) _ = RingModesChangedAsync(wi, modes);
        foreach (var (wi, modeOne, centre) in plainMoves) _ = MovePlainRingIntoModeOneAsync(wi, modeOne, centre);
        foreach (var wi in unsetRings) _ = GiveUnsetRingFactoryModesAsync(wi);
    }

    private readonly HashSet<string> _ringStepSyncTried = new();
    private readonly HashSet<string> _ringPlainMoveTried = new();
    private readonly HashSet<string> _ringFactoryTried = new();

    /// <summary>V29 #190: a ring nobody ever set up gets the four factory modes (Rotate, Zoom, Brush size, Brush hardness) with
    /// the centre button switching them, as Restore factory settings gives it. Latched per tablet and ring, so it can't loop.</summary>
    private async Task GiveUnsetRingFactoryModesAsync(int wheelIndex)
    {
        var modes = RingModeBinding.Defaults.ToList();
        AppSettings.Set(RingModesKey(wheelIndex), RingModeBinding.Serialize(modes));
        bool written = false;
        await ApplyRingBindingsAsync(b =>
        {
            written = DialToggle.ApplyLayout(b, wheelIndex, DialKey(b, wheelIndex), modes, RingCentre.Next);   // V33 #267: a dial too
        });
        AppLog.Info($"Touch Ring {wheelIndex + 1}: nothing was set on it, so it got the four factory modes with the centre button "
                    + "switching them (V29 #190)" + (written ? "." : "; nothing was written."));
        RefreshWheels();
    }

    /// <summary>V29 #158 (Digital Groceries 20 Nov: "plain-ring users move into mode 1"): the ring's plain Clockwise / Anticlockwise keys
    /// become mode 1 and its centre button keeps what it did, so the ring does exactly what it did before; the page then
    /// shows it like every other ring. Latched per table and ring, so it can't loop.</summary>
    private async Task MovePlainRingIntoModeOneAsync(int wheelIndex, RingMode modeOne, RingCentre centre)
    {
        var modes = RingModeBinding.WithModeOne(SavedRingModes(wheelIndex), modeOne);
        AppSettings.Set(RingModesKey(wheelIndex), RingModeBinding.Serialize(modes));
        bool written = false;
        await ApplyRingBindingsAsync(b =>
        {
            written = DialToggle.ApplyLayout(b, wheelIndex, DialKey(b, wheelIndex), modes, centre);   // V33 #267: a dial too
        });
        AppLog.Info($"Touch Ring {wheelIndex + 1}: its plain rows moved into mode 1 (V29 #158; centre button kept: "
                    + (centre.NextMode ? "Next mode" : centre.Other?.Path ?? AuxKeyBinding.Describe(centre.Binding))
                    + (written ? ")." : "); nothing was written."));
        RefreshWheels();
    }

    /// <summary>V29 #158: the centre button's menu. Writes the choice with the current modes (only mode 1 is used when the
    /// choice isn't Next mode). False when nothing could be written; the menu then shows the old choice again.</summary>
    private async Task<bool> SetRingCentreAsync(int wheelIndex, RingCentre centre, IReadOnlyList<RingMode> modes)
    {
        if (!WheelEnabled) return false;
        var wheels = WorkingBindings().WheelBindings;
        if (wheelIndex < 0 || wheelIndex >= wheels.Count) return false;
        AppSettings.Set(RingModesKey(wheelIndex), RingModeBinding.Serialize(modes));
        bool written = false;
        var applied = await ApplyRingBindingsAsync(b =>
        {
            written = DialToggle.ApplyLayout(b, wheelIndex, DialKey(b, wheelIndex), modes, centre);   // V33 #267: a dial too
        });
        AppLog.Info($"Touch Ring {wheelIndex + 1}: the centre button now does "
                    + (centre.NextMode ? "Next mode" : centre.Other?.Path ?? AuxKeyBinding.Describe(centre.Binding))
                    + (applied && written ? "." : " (NOT applied)."));
        return applied && written;
    }

    /// <summary>Version 16: "Touch strip" for a tablet with one, "Left touch strip" / "Right touch strip" for
    /// two (strip 1 is the left one in the Wacom pad report).</summary>
    internal static string StripTitle(int index, int count) =>
        count <= 1 ? Localizer.Te("tablet.strip.one", "Touch Strip")
        : index == 0 ? Localizer.Te("tablet.strip.left", "Left Touch Strip")
        : index == 1 ? Localizer.Te("tablet.strip.right", "Right Touch Strip")
        : Localizer.Te("tablet.strip.n", "Touch Strip {number}").Replace("{number}", (index + 1).ToString());

    /// <summary>TASKS #29: Wacom's word, never "wheel": "Touch Ring" for a tablet with one (the title is hidden
    /// then), "Touch Ring 1" / "Touch Ring 2" for two (Cintiq 24HD).</summary>
    /// <summary>V33 #267 (Digital Groceries, 2 Dec 2026: Dial 1 / Dial 2): the 2025 Intuos Pro's dials.</summary>
    internal static string DialTitle(int index, int count) =>
        count <= 1 ? Localizer.Te("tablet.tab.dial", "Dial")
        : Localizer.Te("tablet.dial.n", "Dial {number}").Replace("{number}", (index + 1).ToString());

    internal static string RingTitle(int index, int count) =>
        count <= 1 ? Localizer.Te("tablet.ring.one", "Touch Ring")
        : Localizer.Te("tablet.ring.n", "Touch Ring {number}").Replace("{number}", (index + 1).ToString());

    /// <summary>TASKS #29 (Digital Groceries, 10 Nov 2026): one ring's / strip's own On/Off. Off keeps its settings aside
    /// (<see cref="WheelOffStore"/>) and empties the ring in the profile; On puts them back. Refused while the main
    /// switch is Off (the switch is greyed then), so the two never clash: the main switch never changes a ring's
    /// own On/Off, and a ring works only when both are On.</summary>
    private async Task SetRingOnAsync(int wheelIndex, bool on)
    {
        var tablet = _profile.Tablet ?? "";
        if (_applyAction == null || !WheelEnabled)
        {
            if (wheelIndex < Wheels.Count) Wheels[wheelIndex].SetOnQuietly(!WheelOffStore.Load(tablet).ContainsKey(wheelIndex + 1));
            return;
        }
        int n = wheelIndex + 1;
        var off = WheelOffStore.Load(tablet);
        if (!on)
        {
            if (off.ContainsKey(n)) return;
            var live = _profile.BindingSettings.WheelBindings;
            if (wheelIndex >= live.Count) return;
            off[n] = WheelOffStore.Copy(live[wheelIndex]);
            WheelOffStore.Save(tablet, off);
            await ApplySettingsChange(p => WheelOffStore.Clear(p.BindingSettings.WheelBindings, new[] { n }));
        }
        else
        {
            if (!off.TryGetValue(n, out var kept)) return;
            off.Remove(n);
            WheelOffStore.Save(tablet, off);
            var one = RadialMenuShare.Current(tablet, EditorAllBindings());   // #170 review: the kept copy may hold an older menu
            await ApplySettingsChange(p =>
            {
                WheelOffStore.Restore(p.BindingSettings.WheelBindings, n, kept);
                if (one != null) RadialMenuShare.Unify(p.BindingSettings, one);
            });
        }
        RefreshWheels();
    }

    private ButtonBinding MakeWheelRow(int wheelIndex, string label, PluginSettingStore? store,
        bool canEdit, Func<int, AuxBinding, Task> apply)
    {
        var binding = AuxKeyBinding.ReadBinding(store); // null = a binding this editor can't model
        return new ButtonBinding(
            index: wheelIndex,
            binding: binding ?? AuxBinding.Unbound,
            isOtherBinding: binding == null,
            otherLabel: binding == null ? GetBindingName(store) : "",
            canEdit: canEdit,
            applyBinding: apply,
            label: label,
            editBinding: _editBinding);
    }

    private Task ApplyWheelRotationAsync(int wheelIndex, bool clockwise, AuxBinding binding)
    {
        if (!WheelEnabled) return Task.CompletedTask;
        var store = AuxKeyBinding.MakeBinding(binding); // null = unbound
        return ApplyBindingMutationAsync(b =>
        {
            var wheels = b.WheelBindings;
            if (wheelIndex < 0 || wheelIndex >= wheels.Count) return;
            if (clockwise) wheels[wheelIndex].ClockwiseRotation = store;
            else wheels[wheelIndex].CounterClockwiseRotation = store;
        });
    }

    private Task ApplyWheelButtonAsync(int wheelIndex, int buttonIndex, AuxBinding binding)
    {
        if (!WheelEnabled) return Task.CompletedTask;
        var store = AuxKeyBinding.MakeBinding(binding); // null = unbound
        return ApplyBindingMutationAsync(b =>
        {
            var wheels = b.WheelBindings;
            if (wheelIndex < 0 || wheelIndex >= wheels.Count) return;
            var buttons = wheels[wheelIndex].WheelButtons;
            if (buttonIndex >= 0 && buttonIndex < buttons.Count) buttons[buttonIndex] = store!;
        });
    }

    // ── Ring modes (Wacom-style): the full list lives in AppSettings; the profile holds the bindings ──
    // Version 16 BETA 2: with an app selected in the Application row, the list and the bindings are that app's
    // (they used to be written to All while the page showed the app's table, so every change snapped back).
    private string RingModesKey(int wheelIndex) => string.IsNullOrEmpty(SelectedAppBundleId)
        ? $"RingModes:{_profile.Tablet}:{wheelIndex}"
        : $"RingModes:{_profile.Tablet}:{wheelIndex}:app:{SelectedAppBundleId}";

    /// <summary>The saved mode list for the selected table; an app without its own list yet starts from All's.</summary>
    private string? SavedRingModes(int wheelIndex)
    {
        var own = AppSettings.Get(RingModesKey(wheelIndex));
        if (!string.IsNullOrEmpty(own) || string.IsNullOrEmpty(SelectedAppBundleId)) return own;
        return AppSettings.Get($"RingModes:{_profile.Tablet}:{wheelIndex}");
    }

    /// <summary>Build N.1: Wacom-like "Default" on the Touch ring page — every wheel's ring modes back to OTA's
    /// four defaults, through the same path as editing a mode (the view confirms first; nothing is saved
    /// to disk here — Save stays the user's).</summary>
    public async Task ResetTouchRingToDefaultsAsync()
    {
        bool ok = true;
        // V29 #158: the factory centre button (Next mode) comes back too.
        for (int wi = 0; wi < Wheels.Count; wi++)
            ok &= Wheels[wi].RingModes?.IsOn == true
                ? await SetRingCentreAsync(wi, RingCentre.Next, RingModeBinding.Defaults.ToList())
                : await RingModesChangedAsync(wi, RingModeBinding.Defaults.ToList());
        RefreshWheels();
        if (ok) ActionConfirmation.Show("confirm.ring_default", "Touch Ring reset");
    }

    /// <summary>Build N.1: "Default" on the ExpressKeys page — OTA's default is every key unbound.</summary>
    public async Task ResetExpressKeysToDefaultsAsync()
    {
        if (!AuxButtonsEnabled) return;
        var scope = AuxKeyOffScope();
        var off = AuxKeyOffStore.Load(scope);
        if (await ApplyBindingMutationAsync(b =>
        {
            AuxKeyOffStore.ClearAll(b.AuxButtons, off);
            AuxKeyOffStore.Save(scope, off);
        }))
            ActionConfirmation.Show("confirm.keys_default", "ExpressKeys reset");
    }

    private Task<bool> RingModesChangedAsync(int wheelIndex, IReadOnlyList<RingMode> modes)
    {
        AppSettings.Set(RingModesKey(wheelIndex), RingModeBinding.Serialize(modes));
        var working = WorkingBindings();
        var wheels = working.WheelBindings;
        // V29 #158: a ring shown as its modes is written with its centre button's choice; a ring that kept its plain rows
        // (set up in OpenTabletDriver) only remembers the list. V33 #267: a dial is read with its toggle key as its centre.
        if (!WheelEnabled || wheelIndex < 0 || wheelIndex >= wheels.Count
            || !RingModeBinding.IsModesLayout(WheelForModes(working, wheels, wheelIndex)))
            return Task.FromResult(true);
        var centre = RingModeBinding.ReadCentre(WheelForModes(working, wheels, wheelIndex));
        return ApplyRingBindingsAsync(b =>
        {
            DialToggle.ApplyLayout(b, wheelIndex, DialKey(b, wheelIndex), modes, centre);   // V33 #267: a dial too
        });
    }

    /// <summary>Version 16 BETA 2: write a ring-mode change to the table on screen (All, or the selected app's,
    /// like every other binding), then keep the pen gate filter in step with every table of this tablet.</summary>
    private async Task<bool> ApplyRingBindingsAsync(Action<BindingSettings> mutate)
    {
        var applied = await ApplyBindingMutationAsync(mutate);
        var tablet = _profile.Tablet ?? "";
        var appTables = PerAppBindingStore.List(tablet).Select(a => a.Bindings).ToList();
        bool gateNeeded = RingModeBinding.UsesSmoothRotate(_profile.BindingSettings) || appTables.Any(RingModeBinding.UsesSmoothRotate);
        bool gateThere = _profile.Filters?.Any(f => f?.Path == RingModeBinding.GateTypeName && f.Enable) == true;
        if (gateNeeded != gateThere)
            await ApplySettingsChange(p => RingModeBinding.SyncGate(p, appTables));
        return applied;
    }

    // Thresholds change rapidly while a slider is dragged — debounce into one apply (and one rebuild)
    // so the slider isn't yanked out from under the drag.
    private readonly Dictionary<(int Wheel, bool Clockwise), double> _pendingThresholds = new();
    private readonly TrailingDebounce _wheelThresholdDebounce = new(350, "wheel threshold");

    private Task ApplyWheelThresholdAsync(int wheelIndex, bool clockwise, double degrees)
    {
        _pendingThresholds[(wheelIndex, clockwise)] = degrees;
        NoteDraftEdit(DraftGroup.WheelThreshold);
        _wheelThresholdDebounce.Schedule(PersistThresholdsAsync);
        return Task.CompletedTask;
    }

    private async Task PersistThresholdsAsync()
    {
        DraftSubmitted(DraftGroup.WheelThreshold);
        if (_pendingThresholds.Count == 0 || !WheelEnabled) return;
        var pending = new Dictionary<(int Wheel, bool Clockwise), double>(_pendingThresholds);
        _pendingThresholds.Clear();
        var about = _deviceData != null ? TabletAboutInfo.From(_deviceData.TabletsWithRemembered, TabletName) : null;
        bool strips = about?.WheelsAreTouchStrips == true;
        // V33 #267: on a dial a step is a whole number of clicks (DialStep), so one click never presses the keys twice.
        int? dialClicks = about?.WheelsAreDials == true ? about.DialClicksPerTurn : null;
        // Version 16: written to the table on screen (All, or the selected app's/pen's), like the ring modes.
        await ApplyBindingMutationAsync(b =>
        {
            var wheels = b.WheelBindings;
            foreach (var (key, deg) in pending)
            {
                if (key.Wheel < 0 || key.Wheel >= wheels.Count) continue;
                // Version 16 BETA 2: the Clockwise row is OTD's Clockwise; a strip's Up row is OTD's
                // CounterClockwise (see RefreshWheels).
                var step = (float)DialStep.Snap(deg, dialClicks);
                if (key.Clockwise != strips) wheels[key.Wheel].ClockwiseActivationThreshold = step;
                else wheels[key.Wheel].CounterClockwiseActivationThreshold = step;
            }
        });
    }

    partial void OnWheelEnabledChanged(bool value)
    {
        if (_suppressWheelEnabledApply) return;
        _ = SetWheelEnabledAsync(value);
    }

    private async Task SetWheelEnabledAsync(bool enabled)
    {
        if (_applyAction == null) return;
        AppSettings.Set(WheelEnabledKey, enabled ? "true" : "false");
        if (!enabled)
        {
            // Suspend: stash the current bindings, then clear them so the wheel does nothing.
            AppSettings.Set(WheelBackupKey, JsonConvert.SerializeObject(_profile.BindingSettings.WheelBindings));
            await ApplySettingsChange(ClearWheels);
        }
        else
        {
            // Resume: restore the stashed rotation/button bindings (if any), then drop the stash.
            var backup = AppSettings.Get(WheelBackupKey);
            var one = RadialMenuShare.Current(_profile.Tablet ?? "", EditorAllBindings());   // #170 review: the stash may hold an older menu
            await ApplySettingsChange(p =>
            {
                RestoreWheels(p, backup);
                if (one != null) RadialMenuShare.Unify(p.BindingSettings, one);
            });
            AppSettings.Set(WheelBackupKey, "");
        }
        // TASKS #29: each ring's own switch is greyed while this one is Off, so rebuild the cards.
        RefreshWheels();
    }

    /// <summary>The Touch Ring switch On again: put the stashed rotation and button bindings back.</summary>
    private static void RestoreWheels(Profile p, string? backup)
    {
        if (string.IsNullOrEmpty(backup)) return;
        try
        {
            var restored = JsonConvert.DeserializeObject<List<WheelBindingSettings>>(backup);
            if (restored == null) return;
            var wheels = p.BindingSettings.WheelBindings;
            for (int i = 0; i < wheels.Count && i < restored.Count; i++)
            {
                wheels[i].ClockwiseRotation = restored[i].ClockwiseRotation;
                wheels[i].CounterClockwiseRotation = restored[i].CounterClockwiseRotation;
                var live = wheels[i].WheelButtons;
                var saved = restored[i].WheelButtons;
                for (int b = 0; b < live.Count && b < saved.Count; b++) live[b] = saved[b];
            }
        }
        catch { /* corrupt stash — leave the (cleared) profile as-is */ }
    }

    // The "Clear all" button and its command are gone (#wheel-row-actions): every row clears itself now,
    // and a wheel has three rows at most. ClearWheels stays — the enable toggle's suspend path uses it to
    // empty the bindings after stashing them.
    private static void ClearWheels(Profile p)
    {
        foreach (var w in p.BindingSettings.WheelBindings)
        {
            w.ClockwiseRotation = null;
            w.CounterClockwiseRotation = null;
            for (int b = 0; b < w.WheelButtons.Count; b++) w.WheelButtons[b] = null!;
        }
    }

    // ── Live wheel feedback: flash the matching rotation row / light a pressed wheel button ──
    private void OnWheelButtons(bool[][] states)
    {
        for (int w = 0; w < Wheels.Count; w++)
        {
            var buttons = Wheels[w].Buttons;
            var wheelStates = w < states.Length ? states[w] : Array.Empty<bool>();
            for (int b = 0; b < buttons.Count; b++)
            {
                bool down = b < wheelStates.Length && wheelStates[b];
                // R18: the centre button (button 0) steps the driver's ring mode; once the plugin has
                // published the new mode, light that mode's badge.
                if (b == 0 && down && !buttons[b].IsPressed && Wheels[w].RingModes is { } rm)
                    DispatcherTimer.RunOnce(() => rm.RefreshFromStateFile(), TimeSpan.FromMilliseconds(80));
                if (down && !buttons[b].IsPressed) NoticeUnsetUse(buttons[b], $"wheel:{w}:button:{b}", TabletDetailTab.Wheels);   // V30 #200 B3
                buttons[b].IsPressed = down;
            }
        }
    }

    // ── Version 3: live pen-button test ──────────────────────────────────────
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PenButtonTestText)), NotifyPropertyChangedFor(nameof(PenButtonTestAlignment))] private bool _penButton1Pressed;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PenButtonTestText)), NotifyPropertyChangedFor(nameof(PenButtonTestAlignment))] private bool _penButton2Pressed;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PenButtonTestText)), NotifyPropertyChangedFor(nameof(PenButtonTestAlignment))] private bool _penButton3Pressed;
    private DispatcherTimer? _penButtonIdle;

    /// <summary>V35 #342c-4: the idle two-line title is centred (the owner, 17 Dec 2026); a pressed button's text stays
    /// left-aligned as before.</summary>
    public Avalonia.Media.TextAlignment PenButtonTestAlignment =>
        PenButton1Pressed || PenButton2Pressed || PenButton3Pressed ? Avalonia.Media.TextAlignment.Left : Avalonia.Media.TextAlignment.Center;

    /// <summary>Under the pen picture: which barrel button the tablet reports as held.</summary>
    public string PenButtonTestText => TestTextFor(new[] { (PenButton1Pressed, 1), (PenButton2Pressed, 2), (PenButton3Pressed, 3) }
        .Where(b => b.Item1).Select(b => b.Item2.ToString()).ToList());

    /// <summary>V29 #180 (Grok 21 Nov): every text the test line can show, so the page keeps the height of the tallest one and the
    /// drawing and cards under it never move when a button is pressed (in French and Russian the line wraps to two lines).</summary>
    public IReadOnlyList<string> PenButtonTestAllTexts => new[]
    {
        TestTextFor(new List<string>()), TestTextFor(new List<string> { "2" }), TestTextFor(new List<string> { "1", "2" }),
        TestTextFor(new List<string> { "1", "2", "3" }),
    };

    private static string TestTextFor(List<string> down)
    {
        if (down.Count == 0)
            return Localizer.Te("tablet.pen.test_or_change", "Press a pen button to test it\nor change its settings");   // V35 #342b, #342c-4 two lines
        if (down.Count == 1)
        {
            var t = Localizer.T("tablet.pen.button_pressed");
            return t == "tablet.pen.button_pressed"
                ? $"Button {down[0]} pressed."
                : t.Replace("{number}", down[0], StringComparison.Ordinal);
        }
        {
            // V29 #183: the join word follows the language (fr 'BOUTONS 1 ET 2', not '1 AND 2')
            var list = string.Join(Localizer.Te("tablet.pen.list_and", " and "), down);
            var t = Localizer.T("tablet.pen.buttons_pressed");
            return t == "tablet.pen.buttons_pressed"
                ? $"Buttons {list} pressed."
                : t.Replace("{list}", list, StringComparison.Ordinal);
        }
    }

    /// <summary>Lights the matching button on the pen picture while it is held. Pen reports stop when the pen
    /// leaves range, so the lights clear after a short quiet spell.</summary>
    public void OnPenButtons(bool[] states)
    {
        SelectPressedPenButton(states.Length > 0 && states[0], states.Length > 1 && states[1], states.Length > 2 && states[2],
            PenButton1Pressed, PenButton2Pressed, PenButton3Pressed);   // V35 #342b
        PenButton1Pressed = states.Length > 0 && states[0];
        PenButton2Pressed = states.Length > 1 && states[1];
        PenButton3Pressed = states.Length > 2 && states[2];
        _penButtonIdle ??= new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background,
            (_, _) => { _penButtonIdle!.Stop(); PenButton1Pressed = PenButton2Pressed = PenButton3Pressed = false; });
        _penButtonIdle.Stop();
        if (PenButton1Pressed || PenButton2Pressed || PenButton3Pressed) _penButtonIdle.Start();
    }

    private void OnWheelPositions(uint?[] positions)
    {
        // TASKS #212 part 4: while "Set up my buttons" is open the ring and strip belong to the sheet (and nothing
        // jumps to a row with nothing on it).
        if (_keyMapping is { } mapping)
        {
            for (int w = 0; w < positions.Length; w++) mapping.OnWheelPosition(w, positions[w]);
            return;
        }
        for (int w = 0; w < Wheels.Count && w < positions.Length; w++)
            Wheels[w].OnAbsolutePosition(positions[w]);
    }

    private void OnWheelDeltas(int[] deltas)
    {
        if (_keyMapping is { } mapping)
        {
            for (int w = 0; w < deltas.Length; w++) mapping.OnWheelDelta(w, deltas[w]);
            return;
        }
        for (int w = 0; w < Wheels.Count && w < deltas.Length; w++)
            Wheels[w].OnRelativeDelta(deltas[w]);
    }

    // TASKS #212 part 4: finger touch only matters to the sheet's touch check.
    private void OnTouches(int fingers) => _keyMapping?.OnTouch(fingers);

    partial void OnAuxButtonsEnabledChanged(bool value)
    {
        if (_suppressAuxEnabledApply) return;
        _ = SetAuxButtonsEnabledAsync(value);
    }

    private async Task SetAuxButtonsEnabledAsync(bool enabled)
    {
        if (_applyAction == null) return;
        AppSettings.Set(AuxEnabledKey, enabled ? "true" : "false");
        if (!enabled)
        {
            // Suspend: stash the current bindings, then write empty ones so the buttons do nothing.
            AppSettings.Set(AuxBackupKey, JsonConvert.SerializeObject(_profile.BindingSettings.AuxButtons));
            await ApplySettingsChange(ClearAux);
        }
        else
        {
            // Resume: restore the stash (if any), then drop it.
            var backup = AppSettings.Get(AuxBackupKey);
            var one = RadialMenuShare.Current(_profile.Tablet ?? "", EditorAllBindings());   // #170 review: the stash may hold an older menu
            await ApplySettingsChange(p =>
            {
                if (string.IsNullOrEmpty(backup)) return;
                RestoreAux(p, backup);
                if (one != null) RadialMenuShare.Unify(p.BindingSettings, one);
            });
            AppSettings.Set(AuxBackupKey, "");
        }
        // The cards' On/Off items and edit buttons follow All buttons.
        RebuildAuxButtonsFromWorking();
    }

    /// <summary>All buttons On again: put the stashed ExpressKey bindings back.</summary>
    private static void RestoreAux(Profile p, string backup)
    {
        try
        {
            var restored = JsonConvert.DeserializeObject<PluginSettingStoreCollection>(backup);
            if (restored == null) return;
            var aux = p.BindingSettings.AuxButtons;
            for (int i = 0; i < aux.Count && i < restored.Count; i++) aux[i] = restored[i];
        }
        catch { /* corrupt stash — leave the (empty) profile as-is */ }
    }

    // A "Clear all" command lived here, wiping every express-key binding and dropping the suspend stash
    // with it. It was one unconfirmed click from losing a dozen mappings with no way back, sitting beside
    // a toggle that keeps them — so the tab lost it (#aux-clear-all). Per-row Clear does the same job
    // deliberately. ClearAux itself stays: suspending the buttons still writes empty bindings.
    private static void ClearAux(Profile p)
    {
        var aux = p.BindingSettings.AuxButtons;
        for (int i = 0; i < aux.Count; i++) aux[i] = null!;
    }

    public string TabletName { get; }

    /// <summary>Brand line for the header — the first word of the name (e.g. "Wacom"), shown small above
    /// the model. Empty when the name is a single word, so the header shows the model alone.</summary>
    public string TabletBrand
    {
        get { var i = TabletName.IndexOf(' '); return i > 0 ? TabletName[..i] : ""; }
    }

    /// <summary>Model line for the header — everything after the first word (e.g. "PTK-670"), or the whole
    /// name when it's a single word.</summary>
    public string TabletModel
    {
        get { var i = TabletName.IndexOf(' '); return i > 0 ? TabletName[(i + 1)..].TrimStart() : TabletName; }
    }

    public bool HasTabletBrand => TabletBrand.Length > 0;

    [ObservableProperty] private string _outputModeShort = "";
    [ObservableProperty] private string _outputModePath = "";
    [ObservableProperty] private bool _canFixOutputMode;
    [ObservableProperty] private bool _isAbsoluteOutputMode;
    [ObservableProperty] private bool _isRelativeOutputMode;
    private bool _skipOutputModeChange;
    public bool HasAreaMapping { get; }

    /// <summary>A tab the page should open on, set by a health-issue "Fix" deep-link (e.g. Display Mapping
    /// for an off-screen mapping) so the fix lands on the tab that carries it rather than the default
    /// About tab. The view reads and clears it on attach; <see cref="TabRequested"/> also fires so a page
    /// that's already visible switches immediately.</summary>
    public TabletDetailTab? PendingTab { get; private set; }

    /// <summary>Raised when a specific tab is requested — handled by the view to switch a page that's
    /// already shown (where re-navigation wouldn't re-attach it).</summary>
    public event Action<TabletDetailTab>? TabRequested;

    /// <summary>Ask the page to open on <paramref name="tab"/>. Call before navigating to it.</summary>
    public void RequestTab(TabletDetailTab tab)
    {
        PendingTab = tab;
        TabRequested?.Invoke(tab);
    }

    /// <summary>Read and clear the pending deep-link tab (one-shot, so navigating back later isn't
    /// forced onto it again).</summary>
    public TabletDetailTab? ConsumePendingTab()
    {
        var tab = PendingTab;
        PendingTab = null;
        return tab;
    }
    // Per-slot views for the visual pen diagram (button slots are null when the pen lacks that button).
    [ObservableProperty] private PenSwitchRowViewModel? _penTipRow;
    [ObservableProperty] private PenSwitchRowViewModel? _penEraserRow;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPenButtons))]
    private PenSwitchRowViewModel? _penButton1Row;
    [ObservableProperty] private PenSwitchRowViewModel? _penButton2Row;
    [ObservableProperty] private PenSwitchRowViewModel? _penButton3Row;

    /// <summary>True when the pen has at least one barrel button — gates the PEN BUTTONS tab (#494), so
    /// pens with none don't show an empty tab.</summary>
    public bool HasPenButtons => PenButton1Row != null;

    [ObservableProperty] private string _auxButtonCount = "0";
    [ObservableProperty] private bool _noAuxButtons;
    [ObservableProperty] private List<ButtonBinding> _auxButtons = [];
    /// <summary>TASKS #212: the same keys in the order they sit on the tablet (the page lists these); see KeysInPlace.</summary>
    [ObservableProperty] private List<ButtonBinding> _auxButtonsInPlace = [];
    /// <summary>One card per filter on the profile (Filters tab). Rebuilt by <see cref="UpdateFiltersDisplay"/>.</summary>
    public ObservableCollection<FilterCardViewModel> Filters { get; } = new();

    /// <summary>False when the profile has no filters — the Filters tab shows its empty state.</summary>
    [ObservableProperty] private bool _hasFilters;
    [ObservableProperty] private string _rawJson = "";

    // ── Pressure curve tab ──────────────────────────────────────

    [ObservableProperty] private PressureCurveSettings _curve = PressureCurveSettings.Default;
    [ObservableProperty] private bool _canEditPressure;

    /// <summary>The curve's softness (−0.9 hard … 0 linear … 0.9 soft) as a bindable value, so it has a
    /// keyboard-operable slider alongside the drag node on the chart (#603). Both write the same
    /// <see cref="PressureCurveSettings.Softness"/>, so they stay in sync.</summary>
    public double Softness
    {
        get => Curve.Softness;
        set { if (Math.Abs(Curve.Softness - value) > 1e-6) Curve = Curve with { Softness = value }; }
    }

    /// <summary>Build O: Wacom-style "Tip Feel" — Soft (left) to Firm (right). The same pressure curve as the
    /// Pressure tab's Softness, mirrored: Soft = +0.9 softness, Firm = −0.9. OTD has one curve for tip and
    /// eraser, so the Eraser Feel slider is this same value.</summary>
    public double TipFeel
    {
        get => -Softness;
        set => Softness = Math.Clamp(-value, SoftnessMin, SoftnessMax);
    }

    /// <summary>V29 #130 (Digital Groceries 18:17): the Tip Feel / Eraser Feel number box, 1 (Soft) to 100 (Firm); 50 is the straight curve.
    /// Typed values are read when the box is left or Enter is pressed; anything that isn't a number puts the real value back.</summary>
    public string TipFeelInput
    {
        get => FeelScale.ToDisplay(TipFeel).ToString(System.Globalization.CultureInfo.InvariantCulture);
        set
        {
            if (TypedValue.TryParse(value, FeelScale.Min, FeelScale.Max, 0, out var v)) TipFeel = FeelScale.FromDisplay((int)v);
            OnPropertyChanged();
        }
    }

    /// <summary>Build O: the Pen tab's Default — the curve back to OTA's default (linear), like Wacom's
    /// Default on the Pen tab. The view confirms first.</summary>
    public void ResetPenFeelToDefault() => Curve = PressureCurveSettings.Default;

    /// <summary>Softness slider bounds — matches the range the curve model accepts (see PressureCurve).</summary>
    public double SoftnessMin => -0.9;
    public double SoftnessMax => 0.9;

    // The Pen Dynamics filter is always enabled internally (#dynamics-always-on); there's no on/off toggle.
    // Users neutralize dynamics by leaving the curve linear and smoothing at 0 (a genuine no-op).
    private PenDynamicsSettings CurrentDynamics =>
        new(Curve, PressureSmoothing, PositionSmoothing, SmoothAfterCurve);

    private double SavedManual(string key, double fallback) =>
        double.TryParse(AppSettings.Get($"{key}:{_profile.Tablet}"), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, 0, 1) : fallback;

    private void NotifyDynamicsStatus() =>
        OnPropertyChanged(nameof(ShowLiveProcessed)); // depends on curve + pressure smoothing (#559)

    [ObservableProperty] private double _pressureSmoothing;
    [ObservableProperty] private double _positionSmoothing;
    [ObservableProperty] private bool _smoothAfterCurve = true;

    public string PressureSmoothingText => PressureSmoothing.ToString("0.00");

    /// <summary>V36 item 57: the typed box next to the Pressure smoothing slider on the new Pen page (every slider has one, TypedValueBoxTests).</summary>
    public string PressureSmoothingInput
    {
        get => PressureSmoothing.ToString("0.00", System.Globalization.CultureInfo.CurrentCulture);
        set
        {
            if (TypedValue.TryParse(value, 0, 0.5, 2, out var v)) PressureSmoothing = v;
            OnPropertyChanged();
        }
    }
    // #251 S3: the user's own decimal sign, like the Mapping tab's numbers (TypedValue.TryParse takes a point or a comma).
    public string PositionSmoothingText => PositionSmoothingScale.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>TASKS #55: Position smoothing as the Pen page shows it, 0 to 10 (one decimal): the driver value
    /// 0 to 0.25 scaled, so 10 is the old 0.25 and a saved 0.25 shows as 10.</summary>
    public double PositionSmoothingScale
    {
        get => PenMovementPolicy.SmoothingToUi(PositionSmoothing, PenSmoothing.MaxPositionSmoothingAmount);
        set
        {
            var ui = Math.Clamp(Math.Round(value, 1), 0, PenMovementPolicy.SmoothingUiMax);
            // The slider echoes its own (rounded) value back; keep the exact saved number when it shows the same.
            if (Math.Abs(PositionSmoothingScale - ui) < 1e-9) return;
            PositionSmoothing = PenMovementPolicy.SmoothingFromUi(ui, PenSmoothing.MaxPositionSmoothingAmount);
        }
    }

    /// <summary>V29 #140: the Position smoothing number box, 0 to 10 with one decimal.</summary>
    public string PositionSmoothingInput
    {
        get => PositionSmoothingText;
        set
        {
            if (TypedValue.TryParse(value, 0, PenMovementPolicy.SmoothingUiMax, 1, out var v)) PositionSmoothingScale = v;
            OnPropertyChanged();
        }
    }

    /// <summary>Upper bound for the position-smoothing slider (#487); heavier smoothing is too laggy to be
    /// useful, so the slider stops here (see <see cref="PenSmoothing.MaxPositionSmoothingAmount"/>).</summary>
    public double PositionSmoothingMax => PenSmoothing.MaxPositionSmoothingAmount;

    /// <summary>Upper bound for the pressure-smoothing slider (#496); past this the lag outweighs the jitter
    /// reduction, so the slider stops here (see <see cref="PenSmoothing.MaxPressureSmoothingAmount"/>).</summary>
    public double PressureSmoothingMax => PenSmoothing.MaxPressureSmoothingAmount;

    private bool _skipCurvePersist;
    private readonly TrailingDebounce _persistDebounce = new(400, "pen dynamics");

    partial void OnPressureSmoothingChanged(double value)
    {
        OnPropertyChanged(nameof(PressureSmoothingText));
        OnPropertyChanged(nameof(PressureSmoothingInput));
        NotifyDynamicsStatus();
        SchedulePersist();
    }

    partial void OnPositionSmoothingChanged(double value)
    {
        OnPropertyChanged(nameof(PositionSmoothingText));
        OnPropertyChanged(nameof(PositionSmoothingScale));
        OnPropertyChanged(nameof(PositionSmoothingInput));
        NotifyDynamicsStatus();
        SchedulePersist();
    }

    partial void OnSmoothAfterCurveChanged(bool value) => SchedulePersist();

    /// <summary>Cut (dead-zone) vs Clamp (floor) below the input minimum.</summary>
    public bool CutBelowMinimum
    {
        get => Curve.MinApproach == PressureMinApproach.Cut;
        set
        {
            var want = value ? PressureMinApproach.Cut : PressureMinApproach.Clamp;
            if (Curve.MinApproach != want) Curve = Curve with { MinApproach = want };
        }
    }

    // Live pressure read-out (#559): the current input pressure, for the LIVE PRESSURE bar's "raw" label.
    // "—" when the pen is up / no pressure is being reported (the read-out shows all the time, so the dash
    // distinguishes "no data" from an actual 0).
    public string LiveInputText => LivePressure is { } v ? v.ToString("0.0000") : "—";

    // The pressure deadzone: the x position of the curve's lower-left node (its input minimum) — pressure below
    // this reads as the output minimum. Shown above the live readouts so the deadzone is explicit when
    // judging why a hovering pen does or doesn't register.
    public string DeadzoneText => Curve.InputMinimum.ToString("0.0000");

    // Live processed pressure for the top pressure-level bar (#559): the raw pressure run through the SAME
    // pipeline the daemon's Pen Dynamics filter uses — curve, then EMA smoothing — via a stateful
    // PenDynamicsProcessor fed each pen sample. So the processed dot reflects smoothing's lag too, not just
    // the curve. (Its exact magnitude tracks the UI sample rate, which may be coarser than the daemon's.)
    private readonly PenDynamicsProcessor _liveProcessor = new();
    [ObservableProperty] private double? _liveProcessed;
    public string LiveProcessedText => LiveProcessed is { } v ? v.ToString("0.0000") : "—";
    partial void OnLiveProcessedChanged(double? value) => OnPropertyChanged(nameof(LiveProcessedText));

    /// <summary>Whether pen dynamics actually change the pressure, so the bar shows a processed dot.</summary>
    public bool ShowLiveProcessed => CurrentDynamics.CurveShapesPressure || CurrentDynamics.HasPressureSmoothing;

    private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

    partial void OnCurveChanged(PressureCurveSettings value)
    {
        OnPropertyChanged(nameof(CutBelowMinimum));
        OnPropertyChanged(nameof(Softness)); // keep the Softness slider in sync with node drags / presets
        OnPropertyChanged(nameof(TipFeel));
        OnPropertyChanged(nameof(TipFeelInput));
        OnPropertyChanged(nameof(DeadzoneText));
        NotifyActiveCurve();   // V29 #180: the curve editor shows the tip's curve while the tip's settings are shown
        NotifyDynamicsStatus();
        SchedulePersist();
    }

    /// <summary>Quick-start curve presets (#103): a Soft→Hard ramp shown as curve thumbnails. The
    /// parameter is the target <see cref="PressureCurveSettings.Softness"/> (0 = linear, &gt;0 soft/concave,
    /// &lt;0 hard/convex); everything else resets to Default so a preset is a clean starting point.</summary>
    [RelayCommand]
    private void ApplyPreset(string softness) => Curve = PressureCurveSettings.Default with
    {
        Softness = double.Parse(softness, System.Globalization.CultureInfo.InvariantCulture),
    };

    // ── Live device-report preview: pen-pressure dot (#102) + aux-button highlight + area map ──
    private readonly DaemonPenInputSource? _penInput;
    [ObservableProperty] private double? _livePressure;
    /// <summary>Live pen position (0..1 over the full tablet area) for the active-area diagram, or
    /// null when no pen is in range. (#250)</summary>
    [ObservableProperty] private double? _livePenX;
    [ObservableProperty] private double? _livePenY;

    /// <summary>With more than one tablet connected, the daemon debug stream interleaves all of them;
    /// only show this profile's tablet (same rule as Diagnostics #190).</summary>
    private bool AcceptDeviceReportForThisTablet(JObject data)
    {
        if (_deviceData is not { DetectedTablets.Count: > 1 }) return true;
        var reportTablet = data["Tablet"]?["Properties"]?["Name"]?.ToString();
        var ourTablet = _profile.Tablet;
        if (reportTablet == null || string.IsNullOrEmpty(ourTablet)) return true;
        return string.Equals(reportTablet, ourTablet, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Raised per pen sample for the pressure tab's preview canvases. The sample carries the pen
    /// position (RawX/RawY, mapped by the view) and the RAW pressure; the second argument is that pressure
    /// after the curve + smoothing, so one canvas can show the signal as it arrives and the other the exact
    /// response you're editing (both work even when Windows Ink is off). A sample with
    /// <c>IsDown == false</c> ends the current stroke.</summary>
    public event Action<PenSample, double>? PreviewSample;

    // Cached raw→desktop mapping (active area → mapped display), rebuilt when live input starts. Null in
    // Relative / unmapped modes. Same context the Scribble page's Driver mode uses; the view does the
    // desktop-pixel → canvas-local step (only it knows where the canvas sits on screen).
    private (TabletDigitizerSpec Digi, MappingArea Input, MappingArea Output, bool Clip, bool Limit)? _previewMapping;

    private void RecomputePreviewMapping()
    {
        // The preview canvas only needs raw→desktop (digitizer + tablet area + display area) — exactly what
        // the Scribble page's Driver mode builds. It deliberately does NOT go through TryCalibrationContext:
        // that also requires DisplayMappingApplier.CurrentlyMapped to match the mapped area to a *connected*
        // display, which can fail on some multi-display layouts (seen on macOS) even when the absolute mapping
        // itself is perfectly valid — leaving the pressure preview dead (#pressure-preview-nomap). That match
        // only matters for calibration (drawing targets on a specific display); the preview never uses it.
        var abs = _profile.AbsoluteModeSettings;
        if (abs?.Tablet is { } t && abs.Display is { } disp
            && t.Width > 0 && t.Height > 0 && disp.Width > 0 && disp.Height > 0
            && _deviceData?.GetDigitizerSpec(_profile.Tablet ?? "") is { } digi)
        {
            _previewMapping = (digi,
                new MappingArea(t.X, t.Y, t.Width, t.Height, t.Rotation),
                new MappingArea(disp.X, disp.Y, disp.Width, disp.Height),
                abs.EnableClipping, abs.EnableAreaLimiting);
        }
        else _previewMapping = null;
    }

    /// <summary>Map a raw tablet point to a virtual-desktop pixel — the same transform that drives the
    /// pointer — or null when there's no absolute mapping (Relative mode). The preview canvas converts this
    /// to a canvas-local position exactly as the Scribble page does.</summary>
    public Vector2? MapRawToDesktop(double rawX, double rawY) =>
        _previewMapping is { } m
            ? AbsolutePositionMapper.MapToDesktop(new Vector2((float)rawX, (float)rawY), m.Digi, m.Input, m.Output, m.Clip, m.Limit)
                + DisplayMappingApplier.DesktopOrigin(Displays) // OTD's space is 0-based; the view wants screen coords
            : null;

    // DeviceReportSample normalizes to 0..1; feed both the pressure dot and the active-area map.
    /// <summary>Which pen end the live pressure displays are showing (R13): the tip and the eraser feed the same
    /// bar, readouts and drawing pads, and share one pressure curve.</summary>
    [ObservableProperty] private string _liveEndText = "";

    // ── Tilt & Rotation tab (V36 item 24, Digital Groceries 21 Dec 2026: "Can we do something similar but better"; built from the owner's own
    // edited picture: live 3D pen, direction gauge, tilt arc, rotation ring, LCD readouts, raw pressure) ──
    [ObservableProperty] private bool _liveHasTilt;
    [ObservableProperty] private double _liveAzimuth;
    [ObservableProperty] private double _liveAltitude = 90;
    [ObservableProperty] private double? _liveRotation;
    [ObservableProperty] private string _liveAzimuthText = "—";
    [ObservableProperty] private string _liveAltitudeText = "—";
    [ObservableProperty] private string _liveRotationText = "0°";   // the owner's mockup v2: "Pens without it show: 0"
    [ObservableProperty] private string _liveRawPressureText = "0";
    [ObservableProperty] private double _liveRawPressureFraction;

    private PenSample? _lastTiltSample;

    private void RefreshLiveTiltPreview()
    {
        if (_lastTiltSample is { } s) UpdateLiveTilt(s);
        else if (DisableTilt)
        {
            LiveHasTilt = false;
            LiveAzimuth = 0;
            LiveAltitude = 90;
            LiveAzimuthText = "—";
            LiveAltitudeText = "—";
        }
    }

    private void UpdateLiveTilt(PenSample s)
    {
        _lastTiltSample = s;
        LiveHasTilt = s.HasTilt;
        if (s.HasTilt)
        {
            // V36 item 24 step 2: the pen picture and numbers show what apps receive (sliders applied); the raw hold feeds "Use how I hold the pen".
            var hadTilt = _lastRawTilt != null;
            _lastRawTilt = new System.Numerics.Vector2((float)s.TiltX, (float)s.TiltY);
            if (!hadTilt) OnPropertyChanged(nameof(CanUseMyHold));
            var shaped = _tiltShape.Apply(_lastRawTilt.Value);
            LiveAzimuth = Domain.DiagnosticsMath.TiltDirectionDegrees(shaped.X, shaped.Y);   // V36 item 67: the page's compass (0° right, 90° toward the user)
            LiveAltitude = Domain.DiagnosticsMath.TiltAltitudeDegrees(shaped.X, shaped.Y);
            LiveAzimuthText = $"{Math.Round(LiveAzimuth) % 360:0}°";
            LiveAltitudeText = $"{Math.Round(LiveAltitude):0}°";
        }
        else { LiveAzimuthText = "—"; LiveAltitudeText = "—"; }
        // V36 item 81 (the owner 25 Dec 2026): with the Tilt switch Off, apps get no tilt, so the picture stays upright and the readouts stop.
        if (DisableTilt)
        {
            // HasTilt false: PenTilt3D draws the pen upright and hides the direction pointer and tilt arc.
            LiveHasTilt = false;
            LiveAzimuth = 0;
            LiveAltitude = 90;
            LiveAzimuthText = "—";
            LiveAltitudeText = "—";
        }
        // Rotation (Twist): only pens that have it (Art Pen) report a non-zero value.
        if (s.Twist != 0) { LiveRotation = _tiltShape.ApplyRotationDegrees(((s.Twist % 360) + 360) % 360); LiveRotationText = $"{Math.Round(LiveRotation.Value):0}°"; }
        else { LiveRotation = null; LiveRotationText = "0°"; }
        // V36 item 81: with Barrel rotation Off, apps get no barrel rotation, so the readout stays 0°.
        if (DisableRotation) { LiveRotation = null; LiveRotationText = "0°"; }
        PenOrientationLog.Record(s.HasTilt && !DisableTilt, LiveAzimuth, LiveAltitude, LiveRotation);   // V36 item 24 step 3: for the diagnostic file
        LiveRawPressureText = s.IsDown ? $"{Math.Round(s.RawPressure):0}" : "0";
        LiveRawPressureFraction = s.IsDown ? Clamp01(s.Pressure) : 0;
    }

    public string TiltTabHeading => Localizer.Te("tilt.heading", "MOVE YOUR PEN OVER THE TABLET\nTO TEST TILT AND ROTATION");
    public string TiltTabTiltLabel => Localizer.Te("tilt.tilt", "Tilt");
    public string TiltTabTiltHint => Localizer.Te("tilt.tilt_hint", "Photoshop, Krita and Clip Studio shape the brush by how you hold the pen.");
    public string TiltTabDirection => Localizer.Te("tilt.direction", "Direction");
    public string TiltTabDirectionSub => Localizer.Te("tilt.direction_sub", "(azimuth)");
    public string TiltTabAltitude => Localizer.Te("tilt.altitude", "Tilt");
    public string TiltTabAltitudeSub => Localizer.Te("tilt.altitude_sub", "(altitude: 90° = upright)");
    public string TiltTabRotation => Localizer.Te("tilt.rotation", "Rotation");
    public string TiltTabRotationSub => Localizer.Te("tilt.rotation_sub", "(Art Pen)");
    public string TiltTabPressure => Localizer.Te("tilt.pressure", "Pressure");
    public string TiltTabRotationNote => Localizer.Te("tilt.rotation_note", "Rotation needs an Art Pen");   // the owner's picture 23 Dec 2026 20:15: one line under the tablet

    private void OnPenSample(PenSample s)
    {
        LiveEndText = s.IsDown ? (s.IsEraser ? "Eraser" : "Pen tip") : "";
        // R15: each end's bar follows only its own reports; the other end reads idle (0%).
        // R18: the bars show the EFFECTIVE pressure: 0 while that end is disabled, the fixed 30% while
        // pressure sensitivity is off, else the reported pressure. The tooltip keeps the raw value.
        _liveTipRaw = s.IsDown && !s.IsEraser ? Clamp01(s.Pressure) : null;
        _liveEraserRaw = s.IsDown && s.IsEraser ? Clamp01(s.Pressure) : null;
        LiveTipPressure = Effective(_liveTipRaw, DisablePenTip, false);
        LiveEraserPressure = Effective(_liveEraserRaw, DisableEraser, true);
        UpdatePressedEnds(s);   // V29 #180: the round Tip / Eraser labels light while that end touches the tablet
        LivePenX = s.X;
        LivePenY = s.Y;
        UpdateLiveTilt(s);   // V36 item 24
        if (s.IsDown)
        {
            double raw = Clamp01(s.Pressure);
            LivePressure = raw;
            // Run the raw sample through the same curve+smoothing pipeline (#559) so the processed dot
            // reflects smoothing's lag. Settings are refreshed each sample to track live edits.
            _liveProcessor.Settings = s.IsEraser ? CurrentDynamics with { Curve = EraserCurve } : CurrentDynamics;   // V29 #180
            // Same rule as the daemon's filter: a sample the curve maps to nothing (hover, the dead zone) is
            // zero pressure and resets the smoothing. Without it, smoothing's tail from the last stroke kept
            // the processed value above zero for hundreds of samples under a pen that reports hover pressure.
            LiveProcessed = _liveProcessor.ProcessSample(raw);
            // Preview canvases get the raw position (RawX/RawY, mapped by the view), the RAW pressure in the
            // sample, and the SHAPED pressure alongside it.
            PreviewSample?.Invoke(s with { Pressure = raw }, LiveProcessed ?? raw);
        }
        else
        {
            LivePressure = null;
            _liveProcessor.ResetPressure(); // next press starts crisp, matching the filter
            LiveProcessed = null;
            PreviewSample?.Invoke(s, s.Pressure); // IsDown = false → the canvases end the stroke
        }
    }

    // Live input/output read-out (#468) tracks the live pressure.
    /// <summary>R14: the live value beside "Current pressure": a whole percent of full pressure, "0%" with the pen up.</summary>
    public string LivePressurePercentText => Percent(LivePressure);

    /// <summary>R15: live pressure of the pen tip only (null while the eraser or nothing is down) — Tablet › Pen's bar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LiveTipPercentText), nameof(LiveTipInputText))]
    private double? _liveTipPressure;
    /// <summary>R15: live pressure of the eraser only — Tablet › Eraser's bar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LiveEraserPercentText), nameof(LiveEraserInputText))]
    private double? _liveEraserPressure;
    public string LiveTipPercentText => Percent(LiveTipPressure);
    public string LiveEraserPercentText => Percent(LiveEraserPressure);
    private double? _liveTipRaw, _liveEraserRaw;
    private double? Effective(double? raw, bool endDisabled, bool eraser) =>
        raw is not { } r ? null : endDisabled ? 0 : DisablePressure ? (r > 0 ? ManualFor(eraser) : 0) : r;
    private double ManualFor(bool eraser) => eraser ? ManualEraserPressure : ManualTipPressure;
    public string LiveTipInputText => _liveTipRaw is { } v ? $"raw {v:0.0000}" : "—";
    public string LiveEraserInputText => _liveEraserRaw is { } v ? $"raw {v:0.0000}" : "—";
    private static string Percent(double? v) => $"{Math.Round((v ?? 0) * 100):0}%";

    partial void OnLivePressureChanged(double? value)
    {
        OnPropertyChanged(nameof(LiveInputText));
        OnPropertyChanged(nameof(LivePressurePercentText));
    }

    // Light up each aux-button card while its physical button is held (express-key live highlight).
    private void OnAuxButtons(bool[] states)
    {
        // TASKS #212: while "Set up my buttons" is open the presses belong to the sheet, and nothing jumps to a key's card.
        var mapping = _keyMapping;
        mapping?.OnKeys(states);
        for (int i = 0; i < AuxButtons.Count; i++)
        {
            bool down = i < states.Length && states[i];
            if (mapping == null && down && !AuxButtons[i].IsPressed) NoticeUnsetUse(AuxButtons[i], $"key:{i}", TabletDetailTab.ExpressKeys);
            AuxButtons[i].IsPressed = down;
        }
    }

    // ── V30 #200 B3 (team vote 23 Nov 2026, "press to find it"): a control with nothing on it that the user presses or turns ──
    // Grok: only while the Tablet App is the front window. Devin: once per control, inside the window, never while drawing.

    /// <summary>Set by the page: true while the app's window is the front window. Until a page sets it, nothing jumps.</summary>
    public Func<bool> IsAppInFront { get; set; } = () => false;

    /// <summary>The page opens <paramref name="tab"/> and brings the control's card into view.</summary>
    public event Action<TabletDetailTab, ButtonBinding>? UnsetControlUsed;

    // Once per control for the whole run of the app (the page's view model is made again on each visit).
    private static readonly HashSet<string> UnsetUseShown = new();
    internal static void ResetUnsetUseShownForTests() { lock (UnsetUseShown) UnsetUseShown.Clear(); }

    private DateTime _lastPenDownUtc = DateTime.MinValue;
    partial void OnTipPressedChanged(bool value) { if (value) _lastPenDownUtc = DateTime.UtcNow; }
    partial void OnEraserPressedChanged(bool value) { if (value) _lastPenDownUtc = DateTime.UtcNow; }

    /// <summary>The time a pen stroke keeps the page still after the pen leaves the surface (a pause between strokes is still drawing).</summary>
    internal static readonly TimeSpan DrawingQuietTime = TimeSpan.FromSeconds(2);

    /// <summary>Returns true when the page jumped to <paramref name="b"/>.</summary>
    internal bool NoticeUnsetUse(ButtonBinding b, string id, TabletDetailTab tab)
    {
        if (!b.IsNotSetUp || b.JustUsed) return false;
        // The All table of the main pen only: a key empty in an app's own table or an extra pen's table may still work from All.
        if (!string.IsNullOrEmpty(SelectedAppBundleId) || !string.IsNullOrEmpty(SelectedPenKey)) return false;
        if (TipPressed || EraserPressed || DateTime.UtcNow - _lastPenDownUtc < DrawingQuietTime) return false;
        if (!IsAppInFront()) return false;
        // V30 build 3 (Digital Groceries 24 Nov, L6.3): only the key pressed last shows the bubble. It moves on every press of an empty key
        // (also one pressed before: key 1, key 2, key 1 again puts it back on key 1); the page itself jumps only once per control.
        if (_lastJustUsed is { } before && !ReferenceEquals(before, b)) before.JustUsed = false;
        _lastJustUsed = b;
        b.JustUsed = true;
        lock (UnsetUseShown)
            if (!UnsetUseShown.Add($"{_profile.Tablet}:{id}")) return false;
        UnsetControlUsed?.Invoke(tab, b);
        return true;
    }
    private ButtonBinding? _lastJustUsed;

    /// <summary>Enables the daemon's device-report stream (live pressure dot + aux highlight). Driven
    /// by the view: on while the Dynamics or ExpressKeys tab is visible, off otherwise.</summary>
    public void StartLiveInput()
    {
        RecomputePreviewMapping(); // resolve the pen-pointer mapping for the preview canvas
        _ = _penInput?.StartAsync();
    }

    /// <summary>Stops the stream and clears any live state so nothing stays lit after we look away.</summary>
    public void StopLiveInput()
    {
        LivePressure = null;
        LiveProcessed = null;
        LiveEndText = "";
        LiveTipPressure = null;
        LiveEraserPressure = null;
        TipPressed = false;
        EraserPressed = false;
        _liveProcessor.ResetPressure();
        LivePenX = null;
        LivePenY = null;
        foreach (var b in AuxButtons) b.IsPressed = false;
        foreach (var w in Wheels) w.ClearLiveState();
        _ = _penInput?.StopAsync();
    }

    /// <summary>Active-area diagram geometry (full + effective area + mapped display), or null when
    /// the tablet has no absolute mapping / digitizer specs. (#250/#252)</summary>
    [ObservableProperty] private TabletAreaInfo? _tabletArea;

    // ── Active-area rotation (#199) ──────────────────────────────────────────────────────────────
    // Rotating the tablet's active area to match physically turning the tablet. OTD applies the TABLET
    // (input) area's Rotation about its centre, and OTA's mapper already honours it — so this is just
    // writing Tablet.Rotation through the normal apply path.

    /// <summary>Current active-area rotation in degrees, normally 0/90/180/270. OTD's own UX can store
    /// any angle, and <see cref="RefreshTabletArea"/> rounds what it finds to whole degrees and
    /// normalises it into 0–359 — so a stored -90 arrives here as 270 and selects it, while a stored
    /// 45.4 arrives as 45 and leaves the dropdown empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedRotation))]
    private int _tabletRotation;

    private static readonly RotationOption[] Rotations =
        [new(0, "None"), new(90, "90°"), new(180, "180°"), new(270, "270°")];

    /// <summary>What the Rotation dropdown lists. An instance property because that is what Avalonia's
    /// bindings look for.</summary>
    public IReadOnlyList<RotationOption> RotationOptions => Rotations;

    /// <summary>The dropdown's selection, which is <see cref="TabletRotation"/> read as one of the four
    /// choices — null, and so an empty box, for any other angle. Setting it applies immediately, as
    /// ticking one of the radio buttons this replaced used to; the write-back the following refresh
    /// causes lands on the value already stored, which <see cref="ApplyRotationAsync"/> ignores.</summary>
    public RotationOption? SelectedRotation
    {
        get => Rotations.FirstOrDefault(o => o.Degrees == TabletRotation);
        set { if (value is { } option) _ = ApplyRotationAsync(option.Degrees); }
    }

    /// <summary>True while a rotation apply is in flight; the dropdown binds it and is unavailable
    /// until the apply lands.</summary>
    ///
    /// <remarks>
    /// This is the radio buttons' behaviour, kept. They were bound to an <c>AsyncRelayCommand</c>, which
    /// reports it cannot execute while it is running and so greyed them out for the duration — a gate
    /// that disappeared when the command became a property setter, and whose absence was a real defect
    /// rather than a tidiness point:
    ///
    /// <para>
    /// <see cref="ApplySettingsChange"/> mutates the profile before awaiting, but
    /// <see cref="TabletRotation"/> is only refreshed once the apply lands. So a second choice made in
    /// that window is compared against the <em>pre-apply</em> rotation: pick 90°, then change your mind
    /// back to None before the first apply returns, and the guard below reads 0 == 0 and drops it. The
    /// refresh then snaps the dropdown to 90°, and the artist's last choice was never submitted.
    /// </para>
    /// </remarks>
    [ObservableProperty] private bool _rotationApplyRunning;

    /// <summary>Set the active-area rotation (0/90/180/270) and apply it, re-fitting the area to the
    /// mapped display so it stays undistorted — for 90/270 the area shrinks to fit the rotated tablet
    /// (#199). Ignores other values defensively, and a value arriving while an apply is still running
    /// (see <see cref="RotationApplyRunning"/>) — the dropdown is disabled by then, so that is a
    /// programmatic write or a queued one, and the refresh will correct what it shows.</summary>
    private async Task ApplyRotationAsync(int deg)
    {
        if (RotationApplyRunning || deg is not (0 or 90 or 180 or 270) || deg == TabletRotation) return;
        RotationApplyRunning = true;
        try
        {
            var dig = _deviceData?.GetTabletDigitizer(_profile.Tablet ?? "") ?? _tabletDigitizer;
            await ApplySettingsChange(p => DisplayMappingApplier.ApplyRotation(p, dig, deg, Displays));
        }
        finally
        {
            RotationApplyRunning = false;
        }
    }

    // ── V36 item 38 (user Briel, 22 Dec 2026: "Maybe the ability of entering numeric values for size and position of the patches could
    //    work?"; layout from Digital Groceries' mockup 22 Dec 16:14): the chosen patch's position and size, in screen pixels from the
    //    top left of the mapped screen, typed in four boxes. A typed value is used on Enter or leaving the box (one Undo step).
    private bool _patchHooked;
    partial void OnPatchFrameChanged(Avalonia.Rect? value)
    {
        if (!_patchHooked)
        {
            _patchHooked = true;
            var weak = new WeakReference<TabletDetailViewModel>(this);
            void Raise() { if (weak.TryGetTarget(out var vm)) Avalonia.Threading.Dispatcher.UIThread.Post(vm.RaiseChosenPatch); }
            ScreenMasks.ChosenChanged += Raise;
            ScreenMasks.Changed += Raise;
        }
        RaiseChosenPatch();
    }

    private void RaiseChosenPatch()
    {
        OnPropertyChanged(nameof(HasChosenPatch));
        OnPropertyChanged(nameof(CanTypePatch));
        OnPropertyChanged(nameof(ChosenPatchX)); OnPropertyChanged(nameof(ChosenPatchY));
        OnPropertyChanged(nameof(ChosenPatchWidth)); OnPropertyChanged(nameof(ChosenPatchHeight));
    }

    private ScreenMasks.Mask? ChosenMask()
    {
        var list = ScreenMasks.Load();
        int i = ScreenMasks.Chosen;
        return i >= 0 && i < list.Count ? list[i] : null;
    }

    /// <summary>A patch is chosen on the drawing (the boxes and Remove patch are usable).</summary>
    public bool HasChosenPatch => ChosenMask() is not null && PatchFrame is not null;

    private string PatchValue(Func<ScreenMasks.Mask, Avalonia.Rect, double> get) =>
        ChosenMask() is { } m && PatchFrame is { } f ? TypedValue.Format(Math.Round(get(m, f)), 0) : "";

    /// <summary>Set one value of the chosen patch, kept inside the mapped screen and at least ScreenMasks.MinSize big.</summary>
    /// <remarks>V36 item 48 M1: with no patch chosen, a typed value goes to the last patch, or makes a new one like a right-click
    /// (ScreenMasks.TypingTarget); making it and setting the value are one Undo step.</remarks>
    private void SetPatchValue(string? text, Func<ScreenMasks.Mask, Avalonia.Rect, double, ScreenMasks.Mask> with)
    {
        if (PatchFrame is not { } f) return;
        if (!TypedValue.TryParse(text, 0, Math.Max(f.Width, f.Height), 0, out var v)) { RaiseChosenPatch(); return; }
        var before = ScreenMasks.Raw();
        var (list, index, created) = ScreenMasks.TypingTarget(ScreenMasks.Load(), ScreenMasks.Chosen, f);
        var m = list[index];
        var n = with(m, f, v);
        double w = Math.Clamp(n.Width, ScreenMasks.MinSize, f.Width), h = Math.Clamp(n.Height, ScreenMasks.MinSize, f.Height);
        double x = Math.Clamp(n.X, f.X, f.Right - w), y = Math.Clamp(n.Y, f.Y, f.Bottom - h);
        var fixedUp = new ScreenMasks.Mask(x, y, w, h);
        if (created || fixedUp != m) { list[index] = fixedUp; ScreenMasks.SaveEdit(list, before); }
        if (created) AppLog.Info("Mapping: a value was typed with no patch: a new patch was made in the middle of the screen.");
        ScreenMasks.Chosen = index;
        RaiseChosenPatch();
    }

    // V36 item 48 M2: arrow keys move the chosen patch; a whole held run (first press to key release) is one Undo step.
    private string? _nudgeBefore;

    /// <summary>Move the chosen patch by (dx, dy) screen pixels. False (and nothing done) when no patch is chosen.</summary>
    public bool NudgeChosenPatch(double dx, double dy)
    {
        if (PatchFrame is not { } f) return false;
        var list = new List<ScreenMasks.Mask>(ScreenMasks.Load());
        int i = ScreenMasks.Chosen;
        if (i < 0 || i >= list.Count) return false;
        _nudgeBefore ??= ScreenMasks.Raw();
        var moved = ScreenMasks.Nudge(list[i], f, dx, dy);
        if (moved != list[i]) { list[i] = moved; ScreenMasks.Save(list); }
        RaiseChosenPatch();
        return true;
    }

    /// <summary>The arrow key was let go: the run of moves becomes one Undo step.</summary>
    public void EndPatchNudge()
    {
        if (_nudgeBefore is not { } before) return;
        _nudgeBefore = null;
        ScreenMasks.SaveEdit(ScreenMasks.Load(), before);
    }

    /// <summary>V36 item 48 M1: the X / Y / Width / Height boxes can be typed in whenever there is a mapped screen (Remove patch still needs a chosen patch).</summary>
    public bool CanTypePatch => PatchFrame is not null;

    public string ChosenPatchX
    {
        get => PatchValue((m, f) => m.X - f.X);
        set => SetPatchValue(value, (m, f, v) => m with { X = f.X + v });
    }
    public string ChosenPatchY
    {
        get => PatchValue((m, f) => m.Y - f.Y);
        set => SetPatchValue(value, (m, f, v) => m with { Y = f.Y + v });
    }
    public string ChosenPatchWidth
    {
        get => PatchValue((m, f) => m.Width);
        set => SetPatchValue(value, (m, f, v) => m with { Width = v });
    }
    public string ChosenPatchHeight
    {
        get => PatchValue((m, f) => m.Height);
        set => SetPatchValue(value, (m, f, v) => m with { Height = v });
    }

    /// <summary>Remove patch: the same as right-clicking the chosen patch.</summary>
    [RelayCommand]
    private void RemoveChosenPatch() { if (ScreenMasks.Remove(ScreenMasks.Chosen)) RaiseChosenPatch(); }

    // ── V36 item 36: the on-screen pop-up's size and transparency (app-wide, RingPopupLook), shown under the Touch Ring tick box ──
    public string[] RingPopupSizes => new[]
    {
        Localizer.Te("tablet.ring.popup_small", "Small"), Localizer.Te("tablet.ring.popup_medium", "Medium"), Localizer.Te("tablet.ring.popup_large", "Large"),
    };
    public string RingPopupSizeLabel => Localizer.Te("tablet.ring.popup_size", "Size");
    public string RingPopupTransparencyLabel => Localizer.Te("tablet.ring.popup_transparency", "Transparency");
    public int RingPopupSizeIndex
    {
        get => RingPopupLook.Size;
        set { if (value < 0) return; RingPopupLook.Size = value; OnPropertyChanged(); }
    }
    public double RingPopupTransparency
    {
        get => RingPopupLook.Transparency;
        set { RingPopupLook.Transparency = (int)Math.Round(value); OnPropertyChanged(); OnPropertyChanged(nameof(RingPopupTransparencyInput)); }
    }
    public string RingPopupTransparencyInput
    {
        get => TypedValue.Format(RingPopupLook.Transparency, 0);
        set
        {
            if (TypedValue.TryParse(value, RingPopupLook.MinTransparency, RingPopupLook.MaxTransparency, 0, out var v)) RingPopupTransparency = v;
            OnPropertyChanged();
        }
    }

    private void RefreshTabletArea()
    {
        var t = _profile.AbsoluteModeSettings?.Tablet;
        TabletRotation = t != null ? (((int)Math.Round(t.Rotation)) % 360 + 360) % 360 : 0;
        // Read the digitizer live: its specs can arrive after this (cached) view-model was created — e.g.
        // when the tablet (re)connects — so we don't rely only on the value captured at construction.
        // That snapshot is the fallback (e.g. the tray dialog has no live device data). Previously only
        // the snapshot was used, so a tablet whose specs weren't ready when its page was first opened
        // stayed stuck on "Active-area details aren't available" until an app restart.
        var dig = _deviceData?.GetTabletDigitizer(_profile.Tablet ?? "") ?? _tabletDigitizer;
        if (t != null && dig is { } d && d.Width > 0 && d.Height > 0)
        {
            var mapped = DisplayMappingApplier.CurrentlyMapped(_profile, Displays);
            TabletArea = new TabletAreaInfo(
                FullWidth: d.Width, FullHeight: d.Height,
                EffWidth: t.Width, EffHeight: t.Height, EffCenterX: t.X, EffCenterY: t.Y,
                HasDisplay: mapped != null,
                DisplayNumber: mapped?.Number ?? 0, DisplayName: mapped?.Name ?? "",
                DisplayWidth: mapped?.Width ?? 0, DisplayHeight: mapped?.Height ?? 0,
                Rotation: t.Rotation);
        }
        else
        {
            TabletArea = null;
        }
        // The stored display-output rectangle (0-based desktop coords; stored X/Y is its centre) for the
        // diagram overlay — null when there's no absolute area to map.
        var disp = _profile.AbsoluteModeSettings?.Display;
        MappedOutput = disp is { Width: > 0, Height: > 0 }
            ? new MappedOutputArea(disp.X - disp.Width / 2f, disp.Y - disp.Height / 2f, disp.Width, disp.Height)
            : null;
        // 19 Dec 2026 (Mapping mockup): the same area in desktop pixels, where the patch boxes live (the tablet drawing shows them).
        PatchFrame = MappedOutput is { } mo && Displays.Count > 0
            ? new Avalonia.Rect(mo.Left + Displays.Min(d => d.X), mo.Top + Displays.Min(d => d.Y), mo.Width, mo.Height)
            : null;
        // The mapped display drives where the calibration overlay pops up (Calibration tab hint).
        OnPropertyChanged(nameof(CalibrationDisplayText));
        OnPropertyChanged(nameof(CalibrationNotNeeded));
        OnPropertyChanged(nameof(CalibrationNotNeededNote));
        // The stored mapping's validity drives the Display Mapping tab's warning/note.
        OnPropertyChanged(nameof(MappingValidity));
        OnPropertyChanged(nameof(IsAllDisplaysMapped));
        OnPropertyChanged(nameof(AllDisplaysSwitch));
        RebuildDisplayRows();
        OnPropertyChanged(nameof(HasSeveralDisplays));
        OnPropertyChanged(nameof(ShowMappingOffScreen));
        OnPropertyChanged(nameof(ShowMappingCustom));
        OnPropertyChanged(nameof(MappingValidityText));
        UpdateActiveAreaSizePercent();
    }

    // ── Active-area editing (#199): interactive resize/move (from the diagram) + a Size slider ──

    /// <summary>Persist an interactive active-area edit from the diagram (it has already clamped the
    /// values to the tablet + rotation). Keeps the aspect lock on.</summary>
    public Task CommitActiveArea(double width, double height, double centerX, double centerY) =>
        ApplySettingsChange(p =>
        {
            if (p.AbsoluteModeSettings?.Tablet is { } t)
            {
                t.Width = (float)width; t.Height = (float)height;
                t.X = (float)centerX; t.Y = (float)centerY;
            }
        });

    /// <summary>Active-area size as a percent (10–100) of the maximum that fits — the Size slider. User
    /// changes are debounced and applied (resizing about the current centre); reads back from the stored
    /// area on every refresh.</summary>
    [ObservableProperty] private double _activeAreaSizePercent = 100;
    private bool _syncingSize;
    private bool _sizeEditPending;   // a user slider edit is in flight (see OnActiveAreaSizePercentChanged)
    private readonly TrailingDebounce _sizeDebounce = new(250, "active area size");

    /// <summary>V29 #140: the active area Size number box, 10 to 100 % with one decimal.</summary>
    public string ActiveAreaSizeInput
    {
        get => TypedValue.Format(ActiveAreaSizePercent, 1);
        set
        {
            if (TypedValue.TryParse(value, 10, 100, 1, out var v)) ActiveAreaSizePercent = v;
            OnPropertyChanged();
        }
    }

    partial void OnActiveAreaSizePercentChanged(double value)
    {
        OnPropertyChanged(nameof(ActiveAreaSizeInput));
        if (_syncingSize) return;   // programmatic sync from the stored area, not a user edit
        // A user edit is now in flight until its debounced apply lands. Guard against the periodic
        // RefreshTabletArea poll (it fires every few hundred ms) clobbering the slider with the *old*
        // stored value mid-debounce — that was the "click a new spot, snaps back to the previous value"
        // bug (#size-snapback).
        _sizeEditPending = true;
        NoteDraftEdit(DraftGroup.Size);
        _sizeDebounce.Schedule(ResizeAsync);
    }

    // Runs on the UI thread: the debounce preserves the context captured when the slider raised its
    // change, and the body reads and writes VM state directly.
    private async Task ResizeAsync()
    {
        DraftSubmitted(DraftGroup.Size);
        var dig = _deviceData?.GetTabletDigitizer(_profile.Tablet ?? "") ?? _tabletDigitizer;
        var output = DisplayMappingApplier.MappedOutputSize(_profile, Displays);   // one monitor, or All displays (19 Dec 2026)
        if (dig is not { } d || output is not { } display) { _sizeEditPending = false; return; }

        var max = SizeSliderMax(d, display);
        float frac = (float)Math.Clamp(ActiveAreaSizePercent / 100.0, 0.1, 1.0);
        var cur = _profile.AbsoluteModeSettings?.Tablet;
        float cx = cur?.X ?? d.Width / 2f, cy = cur?.Y ?? d.Height / 2f;
        var clamped = AreaMappingCalculator.ClampArea(max.Width * frac, max.Height * frac, cx, cy,
            TabletRotation, d.Width, d.Height, max.Width * 0.1f);
        // Clear the guard just before committing: CommitActiveArea mutates _profile synchronously (before
        // its first await), so from here every write-back reads the new value and is safe to apply.
        _sizeEditPending = false;
        await CommitActiveArea(clamped.Width, clamped.Height, clamped.X, clamped.Y);
    }

    /// <summary>The area the Size slider's 100 % stands for. Version 35 (Digital Groceries' 3a7 test, 19 Dec 2026: "The proportion sqare
    /// does not refresh until force proportions is clicked and then unclicked"): with All displays and Force proportions off it is the
    /// whole tablet, as Force proportions off maps it; the slider used to put the screens' shape back every time.</summary>
    private (float Width, float Height) SizeSliderMax((float Width, float Height) d, (float Width, float Height) display)
    {
        if (IsAllDisplaysMapped && !ForceProportions)
            return DisplayMappingApplier.WholeTabletArea(d.Width, d.Height, TabletRotation);
        var fit = AreaMappingCalculator.FitForRotation(d.Width, d.Height, display.Width, display.Height, TabletRotation);
        return (fit.Width, fit.Height);
    }

    // Reflect the stored area's size into the slider without re-triggering an apply.
    /// <summary>Digital Groceries 22 Dec 2026 ("I can enter the value but cant move the slider"): true while the Size slider's handle is
    /// held. The area is re-read from the tablet every few hundred ms; between two debounced applies that wrote the stored size back
    /// into the slider under the pointer, so the handle kept jumping back. Set by the view (Thumb drag started / completed).</summary>
    public bool ActiveAreaSizeDragging
    {
        get => _sizeDragging;
        set => _sizeDragging = value;   // released: the pending debounced apply commits the size; no read-back here
    }
    private bool _sizeDragging;

    private void UpdateActiveAreaSizePercent()
    {
        if (_sizeEditPending || _sizeDragging) return;   // don't overwrite an in-flight user edit or the handle under the pointer
        var t = _profile.AbsoluteModeSettings?.Tablet;
        var dig = _deviceData?.GetTabletDigitizer(_profile.Tablet ?? "") ?? _tabletDigitizer;
        var output = DisplayMappingApplier.MappedOutputSize(_profile, Displays);
        if (t == null || dig is not { } d || output is not { } display) return;
        var max = SizeSliderMax(d, display);
        if (max.Width <= 0) return;
        _syncingSize = true;
        ActiveAreaSizePercent = Math.Round(Math.Clamp(t.Width / max.Width * 100.0, 10, 100));
        _syncingSize = false;
    }

    // ── Active Area tab: read-out of the full vs. effective (used) area ──────────
    // The diagram binds TabletArea directly; these drive the stat cells beside it. All recompute
    // when TabletArea changes (a new mapping applied, displays changed, or profile reloaded).
    partial void OnTabletAreaChanged(TabletAreaInfo? value)
    {
        OnPropertyChanged(nameof(ActiveAreaFullText));
        OnPropertyChanged(nameof(ActiveAreaUsedText));
        OnPropertyChanged(nameof(ActiveAreaUsagePercentText));
        OnPropertyChanged(nameof(FullDiagonalText));
        OnPropertyChanged(nameof(UsedDiagonalText));
        OnPropertyChanged(nameof(FullAspectText));
        OnPropertyChanged(nameof(UsedAspectText));
    }

    public string ActiveAreaFullText => TabletArea is { } a ? FormatSize(a.FullWidth, a.FullHeight) : "—";
    public string ActiveAreaUsedText => TabletArea is { } a ? FormatSize(a.EffWidth, a.EffHeight) : "—";

    /// <summary>Corner-to-corner diagonal of the full tablet area / the effective (active) area — the
    /// TABLET and ACTIVE AREA columns of the mapping-tab comparison table.</summary>
    public string FullDiagonalText => TabletArea is { } a ? FormatLength(Diagonal(a.FullWidth, a.FullHeight)) : "—";
    public string UsedDiagonalText => TabletArea is { } a ? FormatLength(Diagonal(a.EffWidth, a.EffHeight)) : "—";

    private static double Diagonal(double w, double h) => System.Math.Sqrt(w * w + h * h);

    /// <summary>Width-to-height aspect ratio of the full tablet area / the effective (active) area. A
    /// mismatch means the active area is shaped differently from the tablet — expected when it's mapped to
    /// a display whose aspect differs from the tablet's.</summary>
    /// <remarks>
    /// Three decimals, because two cannot tell you what this table exists to tell you. The comparison
    /// people make here is between the two columns, and at two decimals a 16:10 tablet and a 1.602 active
    /// area both read "1.60" — so a real mismatch, which is the thing worth noticing, looks like a match.
    /// The About tab's ratio already uses three for the same reason.
    /// </remarks>
    public string FullAspectText => TabletArea is { FullHeight: > 0 } a ? (a.FullWidth / a.FullHeight).ToString("0.000") : "—";
    public string UsedAspectText => TabletArea is { EffHeight: > 0 } a ? (a.EffWidth / a.EffHeight).ToString("0.000") : "—";

    // Both units, every time (#mapping-units). These used to switch on a toggle beside the table; the
    // format now lives on TabletAboutInfo so this tab and the About tab cannot drift apart.
    private static string FormatLength(double mm) => Domain.TabletAboutInfo.FormatLength(mm);
    private static string FormatSize(double wMm, double hMm) =>
        Domain.TabletAboutInfo.FormatSize(wMm, hMm);

    /// <summary>Share of the full digitizer area covered by the effective area (width×height) — the
    /// ACTIVE AREA column of the "Area" row (the TABLET column is always 100%).</summary>
    public string ActiveAreaUsagePercentText => TabletArea is { FullWidth: > 0, FullHeight: > 0 } a
        ? $"{a.EffWidth * a.EffHeight / (a.FullWidth * a.FullHeight) * 100:0.0}%" : "—";

    /// <summary>Debounce rapid edits (node drags / slider) into a single daemon apply.</summary>
    private void SchedulePersist()
    {
        if (_skipCurvePersist || _applyAction == null || _settings == null) return;
        NoteDraftEdit(DraftGroup.Curve);
        _persistDebounce.Schedule(PersistCurveAsync);
    }

    private PressureCurveSettings? StashedCurve()
    {
        var j = AppSettings.Get(CurveBackupKey);
        if (string.IsNullOrEmpty(j)) return null;
        try { return JsonConvert.DeserializeObject<PressureCurveSettings>(j); } catch { return null; }
    }

    private async Task PersistCurveAsync()
    {
        DraftSubmitted(DraftGroup.Curve);
        if (_applyAction == null || _settings == null) return;
        var draft = _draftGeneration;
        var dynamics = WrittenDynamics();
        // The filter is always enabled internally; users neutralize it with linear/zero settings, not a toggle.
        PressureCurveProfile.Write(_settings, _profile.Tablet ?? "", dynamics, enable: true, eraser: EraserCurve);   // V29 #180: and the eraser's own curve
        // The write mutated _profile.Filters (added/enabled/disabled the DynamicsFilter); reflect that
        // in the Filters tab and JSON view immediately rather than waiting for a manual Refresh.
        UpdateFiltersDisplay();
        TakeOutcome(await SubmitAsync(_settings), draft);
    }

    // ── Smoother fast curves (#40) ──────────────────────────────

    /// <summary>Adds smooth in-between pen points, so fast curves don't show flat pieces in apps that draw straight
    /// lines between points. Costs about one pen report (~5 ms) of delay. Off by default.</summary>
    [ObservableProperty] private bool _smootherCurves;
    private bool _skipInBetweenPersist;

    partial void OnSmootherCurvesChanged(bool value)
    {
        if (_skipInBetweenPersist) return;
        if (_applyAction == null || _settings == null)
        {
            AppLog.Warn($"Smoother fast curves switched {(value ? "on" : "off")} on '{TabletName}' but not saved: this page can't edit settings right now.");
            return;
        }
        AppLog.Info($"Smoother fast curves switched {(value ? "on" : "off")} on '{TabletName}'.");
        _ = PersistSmootherCurvesAsync(value);
    }

    private async Task PersistSmootherCurvesAsync(bool on)
    {
        if (_settings == null) return;
        var draft = _draftGeneration;
        InBetweenProfile.Write(_settings, _profile.Tablet ?? "", on);
        UpdateFiltersDisplay();
        var outcome = await SubmitAsync(_settings);
        var adopted = TakeOutcome(outcome, draft);
        var now = InBetweenProfile.IsOn(_settings, _profile.Tablet ?? "");
        if (now != on)
            AppLog.Warn($"Smoother fast curves: asked for {(on ? "on" : "off")} but the profile now holds {(now ? "on" : "off")} (driver outcome {outcome}).");
        else
            AppLog.Info($"Smoother fast curves {(on ? "on" : "off")} sent to the driver (outcome {outcome}, adopted {adopted}).");
    }

    // ── Other plugins' filters (TASKS #17, Kert) ──────────────

    /// <summary>Turns a filter from another OpenTabletDriver plugin on or off, and remembers the choice so the
    /// app no longer switches it off by itself (<see cref="UserFilterChoices"/>).</summary>
    private async Task PersistUserFilterAsync(string path, bool on)
    {
        if (_settings == null) return;
        var draft = _draftGeneration;
        UserFilterChoices.Set(path, on);
        var profile = _settings.Profiles?.FirstOrDefault(p => p.Tablet == _profile.Tablet) ?? _profile;
        foreach (var store in profile.Filters?.OfType<PluginSettingStore>().Where(f => f.Path == path) ?? Enumerable.Empty<PluginSettingStore>())
            store.Enable = on;
        AppLog.Info($"Filters tab: {(on ? "on" : "off")} {path}");
        // Rebuild the cards after the switch has finished its own click (rebuilding now would remove the switch
        // that is still handling it); this also updates a duplicate card for the same filter, and the JSON tab.
        Dispatcher.UIThread.Post(UpdateFiltersDisplay, DispatcherPriority.Background);
        TakeOutcome(await SubmitAsync(_settings), draft);
    }

    /// <summary>Filters tab intro: what the switches do.</summary>
    public string FiltersIntro => Localizer.Te("filters.intro",
        "Filters from other OpenTabletDriver plugins, for example Antichatter or Radial Follow smoothing, can calm a shaky pointer. Turn one on to use it with this app. If the pen starts to feel odd, turn it off again. For simple smoothing while the pen touches, try Pen › Position smoothing first.");

    // ── Touch trackpad (Discussion #31, BETA) ──────────────────

    [ObservableProperty] private bool _touchTrackpadAvailable;
    [ObservableProperty] private bool _touchTrackpadEnabled;
    private bool _skipTouchPersist;

    partial void OnTouchTrackpadEnabledChanged(bool value)
    {
        RefreshAbout();
        if (_skipTouchPersist || _applyAction == null || _settings == null) return;
        _ = PersistTouchTrackpadAsync(value);
    }

    private async Task PersistTouchTrackpadAsync(bool on)
    {
        if (_settings == null) return;
        var draft = _draftGeneration;
        Domain.TouchTrackpad.Write(_settings, _profile.Tablet ?? "", on);
        UpdateFiltersDisplay();
        TakeOutcome(await SubmitAsync(_settings), draft);
    }

    // Version 29 (#90, Daniel): how fast one finger moves the pointer, and the scroll glide.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TouchSpeedText))]
    [NotifyPropertyChangedFor(nameof(TouchSpeedMultiplierText))]
    private double _touchSpeed = Domain.TouchTrackpad.DefaultTouchSpeed;
    [ObservableProperty] private bool _scrollMomentum;

    public string TouchSpeedText => ((int)Math.Round(TouchSpeed)).ToString();
    public string TouchSpeedLabel => Localizer.Te("tablet.about.touch_speed", "Touch speed");
    public string TouchSpeedHint => Localizer.Te("tablet.about.touch_speed_hint",
        "How far the pointer goes when one finger moves. Higher is faster. 50 is the speed of Version 28.");
    public string ScrollMomentumLabel => Localizer.Te("tablet.about.scroll_momentum", "Scroll momentum");
    public string ScrollMomentumHint => Localizer.Te("tablet.about.scroll_momentum_hint",
        "Two-finger scrolling keeps going for a moment after you lift your fingers, then slows to a stop, like a Mac trackpad. Touch the tablet to stop it.");

    private readonly TrailingDebounce _touchPersistDebounce = new(300, "touch");

    partial void OnTouchSpeedChanged(double value) => SchedulePersistTouchFeel();
    partial void OnScrollMomentumChanged(bool value) => SchedulePersistTouchFeel();

    private void SchedulePersistTouchFeel()
    {
        if (_skipTouchPersist || _applyAction == null || _settings == null) return;
        NoteDraftEdit(DraftGroup.Touch);
        _touchPersistDebounce.Schedule(PersistTouchFeelAsync);
    }

    // ── Touch tab (V36 item 22, Digital Groceries 21 Dec 2026: "We need a new app tab for Touch settings similar to the mocktab app";
    // layout from the owner's own picture: one settings column, the live touch view on the right) ──
    [ObservableProperty] private bool _touchTapToClick = true;
    [ObservableProperty] private bool _touchTwoFingerRightClick = true;
    [ObservableProperty] private bool _touchTwoFingerScroll = true;
    [ObservableProperty] private bool _touchReverseScroll;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TouchPalmRejectionText))]
    private double _touchPalmRejectionMs = Domain.TouchTrackpad.DefaultPalmRejectionMs;
    public string TouchPalmRejectionText => (TouchPalmRejectionMs / 1000.0).ToString("0.0") + " s";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TouchWholeSurface))]
    private Avalonia.Rect _touchArea = new(0, 0, 1, 1);
    public bool TouchWholeSurface => TouchArea.X <= 0 && TouchArea.Y <= 0 && TouchArea.Right >= 1 && TouchArea.Bottom >= 1;

    /// <summary>The Touch tab shows only for a tablet with a touch sensor (Digital Groceries 21 Dec 2026, asked "Should the Touch tab only
    /// appear for tablets that have touch?": "Yes").</summary>
    public bool ShowTouchTab => TouchTrackpadAvailable;
    partial void OnTouchTrackpadAvailableChanged(bool value) => OnPropertyChanged(nameof(ShowTouchTab));

    private void LoadTouchOptions(Domain.TouchTrackpad.TouchOptions o)
    {
        TouchTapToClick = o.TapToClick;
        TouchTwoFingerRightClick = o.TwoFingerRightClick;
        TouchTwoFingerScroll = o.TwoFingerScroll;
        TouchReverseScroll = o.ReverseScroll;
        TouchPalmRejectionMs = o.PalmRejectionMs;
        TouchArea = new Avalonia.Rect(o.AreaLeft, o.AreaTop, Math.Max(0, o.AreaRight - o.AreaLeft), Math.Max(0, o.AreaBottom - o.AreaTop));
        TouchThreeFingerDrag = o.ThreeFingerDrag;
        TouchPinchToZoom = o.PinchToZoom;
        TouchRotate = o.Rotate;
        TouchSwipeLeftKeys = o.SwipeLeftKeys;
        TouchSwipeRightKeys = o.SwipeRightKeys;
        TouchFourTapKeys = o.FourTapKeys;
    }

    private Domain.TouchTrackpad.TouchOptions CurrentTouchOptions() => new(TouchTapToClick, TouchTwoFingerRightClick, TouchTwoFingerScroll,
        TouchReverseScroll, (int)Math.Round(TouchPalmRejectionMs), (float)TouchArea.X, (float)TouchArea.Y, (float)TouchArea.Right, (float)TouchArea.Bottom,
        TouchThreeFingerDrag, TouchPinchToZoom, TouchRotate, TouchSwipeLeftKeys, TouchSwipeRightKeys, TouchFourTapKeys);

    partial void OnTouchTapToClickChanged(bool value) => SchedulePersistTouchFeel();
    partial void OnTouchTwoFingerRightClickChanged(bool value) => SchedulePersistTouchFeel();
    partial void OnTouchTwoFingerScrollChanged(bool value) => SchedulePersistTouchFeel();
    partial void OnTouchReverseScrollChanged(bool value) => SchedulePersistTouchFeel();
    partial void OnTouchPalmRejectionMsChanged(double value) => SchedulePersistTouchFeel();
    partial void OnTouchAreaChanged(Avalonia.Rect value) => SchedulePersistTouchFeel();

    public string TouchOnLabel => Localizer.Te("touch.on", "Touch");
    public string TouchOnHint => Localizer.Te("touch.on_hint", "Your fingers move the pointer, click and scroll.");
    public string TouchPointerLabel => Localizer.Te("touch.pointer", "Pointer");
    public string TouchTapToClickLabel => Localizer.Te("touch.tap_to_click", "Tap to click");
    public string TouchTwoFingerRightClickLabel => Localizer.Te("touch.two_finger_right_click", "2-finger right-click");
    public string TouchGesturesLabel => Localizer.Te("touch.gestures", "Gestures");
    public string TouchTwoFingerScrollLabel => Localizer.Te("touch.two_finger_scroll", "Two-finger scroll");
    public string TouchReverseLabel => Localizer.Te("touch.reverse", "Reverse direction");
    public string TouchAreaLabel => Localizer.Te("touch.area", "Touch area");
    public string TouchAreaHint => Localizer.Te("touch.area_hint", "Drag the green corners to limit touch to part of the surface.");
    public string TouchWholeSurfaceLabel => Localizer.Te("touch.whole_surface", "Whole surface");
    public string TouchPalmLabel => Localizer.Te("touch.palm", "Palm rejection");
    public string TouchPalmHint => Localizer.Te("touch.palm_hint", "Touch stays off this long after the pen leaves the tablet.");

    /// <summary>The owner's picture: Touch speed as a multiplier ("1.00×"); 50 = 1.00×, each 25 up doubles, each 25 down halves (the filter's rule).</summary>
    public string TouchSpeedMultiplierText => $"{Math.Pow(2, (TouchSpeed - 50) / 25.0):0.00}×";

    [ObservableProperty] private bool _touchThreeFingerDrag;
    [ObservableProperty] private bool _touchPinchToZoom;
    [ObservableProperty] private bool _touchRotate;
    partial void OnTouchThreeFingerDragChanged(bool value) => SchedulePersistTouchFeel();
    partial void OnTouchPinchToZoomChanged(bool value) => SchedulePersistTouchFeel();
    partial void OnTouchRotateChanged(bool value) => SchedulePersistTouchFeel();

    /// <summary>Bamboo Pen &amp; Touch tablets report 2 fingers only.</summary>
    public bool TouchHasThreeFingers => !(_profile.Tablet ?? "").StartsWith("Wacom CTH-", StringComparison.Ordinal);

    // Your own gestures: keys (the OTD multi-key text, e.g. "Application+Z"), chosen with the ExpressKeys' Change… menu (keys only).
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TouchSwipeLeftText))] private string _touchSwipeLeftKeys = Domain.TouchTrackpad.DefaultSwipeLeftKeys;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TouchSwipeRightText))] private string _touchSwipeRightKeys = Domain.TouchTrackpad.DefaultSwipeRightKeys;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TouchFourTapText))] private string _touchFourTapKeys = Domain.TouchTrackpad.DefaultFourTapKeys;
    partial void OnTouchSwipeLeftKeysChanged(string value) => SchedulePersistTouchFeel();
    partial void OnTouchSwipeRightKeysChanged(string value) => SchedulePersistTouchFeel();
    partial void OnTouchFourTapKeysChanged(string value) => SchedulePersistTouchFeel();
    public string TouchSwipeLeftText => TouchKeysName(TouchSwipeLeftKeys);
    public string TouchSwipeRightText => TouchKeysName(TouchSwipeRightKeys);
    public string TouchFourTapText => TouchKeysName(TouchFourTapKeys);

    static string TouchKeysName(string keys)
    {
        if (string.IsNullOrEmpty(keys)) return Localizer.Te("touch.gesture_off", "Not set");
        if (keys == "F11") return Localizer.Te("touch.show_desktop", "Show desktop");
        return Domain.AuxKeyBinding.ParseKeys(keys) is { } combo
            ? Domain.AuxKeyBinding.Describe(new Domain.AuxBinding(Domain.AuxKind.Keyboard, combo, Domain.AuxKeyBinding.None, Domain.AuxKeyBinding.None))
            : keys;
    }

    [RelayCommand]
    private async Task ChangeTouchGesture(string? which)
    {
        if (_editBinding == null) return;
        var (keys, label) = which switch
        {
            "TouchSwipeLeft" => (TouchSwipeLeftKeys, TouchSwipeLeftLabel),
            "TouchSwipeRight" => (TouchSwipeRightKeys, TouchSwipeRightLabel),
            _ => (TouchFourTapKeys, TouchFourTapLabel),
        };
        var current = Domain.AuxKeyBinding.ParseKeys(keys) is { } c
            ? new Domain.AuxBinding(Domain.AuxKind.Keyboard, c, Domain.AuxKeyBinding.None, Domain.AuxKeyBinding.None)
            : Domain.AuxBinding.Unbound;
        Domain.AuxBinding? chosen;
        using (BindingEditorContext.KeysOnlyScope()) chosen = await _editBinding(current, $"{TouchOwnGesturesLabel} · {label}");
        if (chosen == null) return;   // Cancel
        var newKeys = chosen.Kind == Domain.AuxKind.Keyboard ? Domain.AuxKeyBinding.FormatKeys(chosen.Combo) : "";
        switch (which)
        {
            case "TouchSwipeLeft": TouchSwipeLeftKeys = newKeys; break;
            case "TouchSwipeRight": TouchSwipeRightKeys = newKeys; break;
            default: TouchFourTapKeys = newKeys; break;
        }
    }

    // Live view: where the fingers are and what they are doing.
    [ObservableProperty] private IReadOnlyList<Avalonia.Point>? _liveTouches;
    [ObservableProperty] private string? _liveTouchStatus;

    private void OnTouchPoints(List<(double X, double Y)> points)
    {
        LiveTouches = points.Select(p => new Avalonia.Point(p.X, p.Y)).ToList();
        LiveTouchStatus = points.Count switch
        {
            0 => null,
            1 => Localizer.Te("touch.status_1", "1 finger: moving the pointer"),
            2 => Localizer.Te("touch.status_2", "2 fingers: scrolling"),
            3 => TouchThreeFingerDrag ? Localizer.Te("touch.status_3_drag", "3 fingers: dragging") : Localizer.Te("touch.status_3", "3 fingers"),
            _ => Localizer.Te("touch.status_4", "4 fingers"),
        };
    }

    public string TouchTestHeading => Localizer.Te("touch.test_heading", "TOUCH THE TABLET TO TEST IT");
    public string TouchThreeFingerDragLabel => Localizer.Te("touch.three_finger_drag", "3-finger drag");
    public string TouchBambooNote => Localizer.Te("touch.bamboo_note", "Not on Bamboo tablets (2 fingers only).");
    public string TouchPinchLabel => Localizer.Te("touch.pinch", "Pinch to zoom");
    public string TouchRotateLabel => Localizer.Te("touch.rotate", "Rotate");
    public string TouchOwnGesturesLabel => Localizer.Te("touch.own_gestures", "Your own gestures");
    public string TouchSwipeLeftLabel => Localizer.Te("touch.swipe_left", "3 fingers swipe ←");
    public string TouchSwipeRightLabel => Localizer.Te("touch.swipe_right", "3 fingers swipe →");
    public string TouchFourTapLabel => Localizer.Te("touch.four_tap", "4 fingers tap");
    public string TouchChangeLabel => Localizer.Te("touch.change", "Change…");

    [RelayCommand]
    private void TouchWholeSurfaceArea() => TouchArea = new Avalonia.Rect(0, 0, 1, 1);

    private async Task PersistTouchFeelAsync()
    {
        DraftSubmitted(DraftGroup.Touch);
        if (_applyAction == null || _settings == null) return;
        var draft = _draftGeneration;
        Domain.TouchTrackpad.WriteFeel(_settings, _profile.Tablet ?? "", (int)Math.Round(TouchSpeed), ScrollMomentum);
        Domain.TouchTrackpad.WriteOptions(_settings, _profile.Tablet ?? "", CurrentTouchOptions());
        UpdateFiltersDisplay();
        AppLog.Info($"Touch: speed {(int)Math.Round(TouchSpeed)}, scroll momentum {(ScrollMomentum ? "on" : "off")} for {_profile.Tablet}.");
        TakeOutcome(await SubmitAsync(_settings), draft);
    }

    // ── Hover limit tab (#188) ──────────────────────────────────

    public const int DefaultMaxHoverDistance = 127; // sensible mid-point when first enabled (range 0-255)
    public int HoverDistanceMax => HoverProfile.MaxDistance;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HoverControlsOpacity))]
    private bool _hoverLimitEnabled;
    [ObservableProperty] private bool _canEditHover;
    [ObservableProperty] private double _maxHoverDistance = DefaultMaxHoverDistance;
    /// <summary>Only track while the pen is in the tablet's near-proximity band (Wacom's default). (#311)</summary>
    [ObservableProperty] private bool _nearProximityOnly;

    /// <summary>Test build 4 (the owner, 1 Dec 2026: "255 what?"): the tablet's 1 to 255 has no unit, so it is shown as a
    /// percentage of the furthest the tablet can sense. 255 is 100 % (no limit); the lowest step still shows 1 %.</summary>
    public string MaxHoverDistanceText => HoverPercent(MaxHoverDistance) + " %";
    public static int HoverPercent(double raw) => System.Math.Clamp((int)System.Math.Round(raw / 255.0 * 100), 1, 100);
    /// <summary>Dim the hover controls when the limit is off so they read as inactive (like Dynamics).</summary>
    public double HoverControlsOpacity => HoverLimitEnabled ? 1.0 : 0.4;

    private bool _skipHoverPersist;
    private readonly TrailingDebounce _hoverPersistDebounce = new(400, "hover");

    partial void OnHoverLimitEnabledChanged(bool value) => SchedulePersistHover();
    partial void OnNearProximityOnlyChanged(bool value) => SchedulePersistHover();

    partial void OnMaxHoverDistanceChanged(double value)
    {
        OnPropertyChanged(nameof(MaxHoverDistanceText));
        SchedulePersistHover();
    }

    private void SchedulePersistHover()
    {
        if (_skipHoverPersist || _applyAction == null || _settings == null) return;
        NoteDraftEdit(DraftGroup.Hover);
        _hoverPersistDebounce.Schedule(PersistHoverAsync);
    }

    private async Task PersistHoverAsync()
    {
        DraftSubmitted(DraftGroup.Hover);
        if (_applyAction == null || _settings == null) return;
        var draft = _draftGeneration;
        HoverProfile.Write(_settings, _profile.Tablet ?? "", (int)MaxHoverDistance, HoverLimitEnabled, NearProximityOnly);
        UpdateFiltersDisplay();
        TakeOutcome(await SubmitAsync(_settings), draft);
    }

    /// <summary>
    /// Close policy (#736): pending edits are <b>cancelled</b>, not flushed.
    ///
    /// These view models are cached for the life of the app and disposed only during shutdown, a few
    /// lines before the session itself goes away. Flushing here would mean a daemon RPC plus a disk write
    /// racing teardown, and the flush would have to be awaited from a synchronous Dispose on the UI
    /// thread — the callbacks marshal back to that same thread, so blocking on them would deadlock.
    ///
    /// The cost is that an edit made inside the 250–400 ms before quitting is dropped. That is the
    /// deliberate trade: previously those callbacks still fired, pushing settings at a half-disposed
    /// session. Flushing safely needs the debounce to be owned by something that can be awaited before
    /// teardown, which belongs with the settings-coordinator extraction (#740).
    /// </summary>
    public void Dispose()
    {
        if (_deviceData != null)
        {
            _deviceData.DataLoaded -= RefreshDetectionStatus;
            _deviceData.DataLoaded -= RefreshConfigOverride;
        }
        DeveloperSettings.Instance.PropertyChanged -= OnDeveloperSettingsChanged;
        StopLiveInput();
        _wheelThresholdDebounce.Dispose();
        _persistDebounce.Dispose();
        _sizeDebounce.Dispose();
        _hoverPersistDebounce.Dispose();
        _touchPersistDebounce.Dispose();
        _mappingApplyGate.Dispose();
    }
}
