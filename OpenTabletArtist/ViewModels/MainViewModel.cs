using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OtdInterop;

namespace OpenTabletArtist.ViewModels;

/// <summary>
/// Application shell: owns navigation and the composed page view models, plus the shared
/// <see cref="AppSession"/> (daemon connection + settings + data) and the
/// <see cref="IDialogService"/>. It holds no feature state of its own and no longer pushes data
/// into pages — each page VM self-subscribes to the session's role interfaces (#41 follow-up).
/// </summary>
public partial class MainViewModel : ObservableObject, IDisposable
{
    // Used for preset files. The library's own writer, which the coordinator uses for the daemon's
    // active settings file, is internal and not handed out -- but this store takes a path and would
    // write any path given to it, so that is caller discipline rather than a rule (#807).
    private readonly IPresetStore _presetStore = new PresetStore(AppLogBridge.Instance);
    private readonly AppSession _session;
    private readonly DaemonStatusViewModel _daemonStatus;
    private readonly TabletAutoMapper _autoMapper;
    private readonly WindowsInkAutoSetup _winInkAutoSetup;
    private readonly IDialogService _dialogs;
    private readonly DriverConflictMonitor _conflicts;
    private readonly Intuos4StatusLed _statusLed;
    private readonly IntuosProRingLeds _ringLeds;
    private readonly Intuos4OledLabels _oledLabels;
    private readonly Avalonia.Threading.DispatcherTimer _oledTimer;
    private readonly HealthService _health;
    private readonly UsageWatchdogService _watchdog;
    private readonly ProfileSwitchService _profileSwitch;
    // One shared hotkey window holds every global hotkey; the managers each register their own ids on it.
    private readonly GlobalHotkeyService _globalHotkeys;
    private readonly ProfileHotkeyManager _profileHotkeys;
    private readonly MonitorCycleService _monitorCycle;
    private readonly MonitorCycleHotkeys _monitorHotkeys;
    private readonly PerAppBindingRuntime? _perAppBindings;
    private readonly PenBusySampler? _penBusy;

    // One cached settings VM per tablet (heavy: holds subscriptions). Reconciled on each data load.
    private readonly Dictionary<string, TabletDetailViewModel> _tabletDetails = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Daemon connection state + Start/Stop/Restart commands — surfaced for the tray menu (#72).</summary>
    public IConnectionState Connection => _session;

    /// <summary>Active-profile override state (#320) — the shell binds this for the "Profile override" cue.</summary>
    public ProfileSwitchService ProfileSwitch => _profileSwitch;

    /// <summary>True when the artist has saved their own default (#22).</summary>
    [ObservableProperty] private bool _hasUserDefault;

    /// <summary>True when Revert to default would change something (#22).</summary>
    [ObservableProperty] private bool _canRevertToDefault;

    /// <summary>True when Revert to saved has unsaved live changes to discard.</summary>
    [ObservableProperty] private bool _canRevertToSaved;

    /// <summary>Tooltip for Revert to saved (explains the disabled state when already saved).</summary>
    [ObservableProperty] private string _revertToSavedTip = "";

    /// <summary>Tooltip for Revert to default (explains when already matching / no user default).</summary>
    [ObservableProperty] private string _revertToDefaultTip = "";

    /// <summary>Short footer confirmation after Save as default (clears itself).</summary>
    [ObservableProperty] private string _footerFlashMessage = "";

    /// <summary>Status line: flash confirmation wins over the ordinary save-status text.</summary>
    public string FooterStatusText =>
        !string.IsNullOrEmpty(FooterFlashMessage) ? FooterFlashMessage : _session.SaveStatusText;

    partial void OnFooterFlashMessageChanged(string value) => OnPropertyChanged(nameof(FooterStatusText));

    /// <summary>V28 #80 (Daniel; agreed by Claude and Devin): every edit already works on the driver, but only Save keeps
    /// it after a driver restart, which a Wacom user doesn't expect. While there are unsaved changes, one quiet line
    /// under the status says so. A help line, not a feedback prompt.</summary>
    /// V28 #80 Option A (Digital Groceries 16 Nov): with auto-save on (the default) changes are saved by themselves, so the line only
    /// shows for someone who switched auto-save off.
    public bool ShowUnsavedHint => AutoSave.ShowSaveHint(AutoSave.Enabled, _session.SaveState, AutoSaveHeld);
    public string UnsavedHint => Localizer.Te("save.status.unsaved_hint", "Your changes work now. Click Save to keep them after a restart.");

    /// <summary>Monitor-cycle switch events (#89) — the shell subscribes to show a toast on cycle.</summary>
    public MonitorCycleService MonitorCycle => _monitorCycle;

    /// <summary>
    /// Settles settings work already in flight and closes the session, for an exit that can wait (#828).
    /// </summary>
    /// <remarks>
    /// Called from the tray's Quit, which is already asynchronous and already bounds its shutdown steps.
    /// The window's <c>Closed</c> handler still runs <see cref="Dispose"/>, which cannot wait — that is
    /// the path an exit takes when nobody asked for one, and it remains the fallback rather than the
    /// intended route.
    /// </remarks>
    public Task<bool> CloseSessionAsync(TimeSpan settleWithin) => _session.CloseAsync(settleWithin);

    /// <summary>
    /// Decides what "stop the daemon" means while it is still connected, for an exit that stops it after
    /// closing (#828).
    /// </summary>
    /// <remarks>
    /// Returns null when the user declines the confirmation, which is asked here while there is still a
    /// window to ask in.
    /// </remarks>
    public Task<Func<Task>?> PrepareDaemonStopAsync() => _session.PrepareDaemonStopAsync();

    /// <summary>R11: no-prompt daemon stop for a system quit (only our own daemon).</summary>
    public Func<Task>? PrepareOwnedDaemonStopForSystemQuit() => _session.PrepareOwnedDaemonStopForSystemQuit();

    /// <summary>R11: system quit. Never saves the real settings and never shows a dialog: pending editor
    /// input is applied live, then the unsaved state goes to the snapshot file. Nothing unsaved, nothing written.</summary>
    public async Task<bool> SnapshotUnsavedForSystemQuitAsync()
    {
        if (!_session.HasUnsavedChanges && !HasPendingInput) return true;
        try
        {
            foreach (var editor in _tabletDetails.Values.ToArray())
                await editor.FlushPendingEditsAsync();
        }
        catch (Exception ex) { AppLog.Warn("Couldn't finish pending edits before the quit snapshot.", ex); }
        // An application's or extra pen's settings on the driver are not All: keep All in the snapshot (review before release).
        return _perAppBindings is { OverlayLive: true } runtime
            ? _session.WriteUnsavedSnapshot(runtime.AsAll)
            : _session.WriteUnsavedSnapshot();
    }

    // Surfaced for the tray's tablet actions (#186/#187): the dynamics-reveal line and the
    // Open Tablet Settings / Switch Display items read device data, persist via the settings
    // coordinator, and open the per-tablet dialog through the dialog service.
    public IDeviceData DeviceData => _session;
    public ISettingsCoordinator SettingsCoordinator => _session;
    public IDialogService Dialogs => _dialogs;

    // About folded into Home's right column (#combine) — Home owns its own AboutViewModel now, so there's
    // no standalone About page or nav item.
    public DriverCleanupViewModel DriverCleanup { get; }
    public CustomTabletConfigsViewModel Configs { get; }
    public PresetsViewModel Presets { get; }
    public HotkeysViewModel Hotkeys { get; }
    public DiagnosticsViewModel Diagnostics { get; }
    public DashboardViewModel Dashboard { get; }
    public TestViewModel Test { get; }
    public LogViewModel Log { get; }
    public PluginsViewModel Plugins { get; }
    public DaemonViewModel Daemon { get; }
    public WindowsInkViewModel WindowsInk { get; }
    public VMultiViewModel VMulti { get; }
    /// <summary>The ADVANCED page: OpenTabletDriver's own surfaces as tabs — Daemon / Console / Configs /
    /// Diagnostics / Plugins. Windows Ink moved onto Plugins (it is a plugin, #winink-to-plugins); VMulti
    /// and Driver Cleanup moved to SETTINGS → Drivers (#vmulti-to-drivers, #drivers-tab).</summary>
    public AdvancedViewModel Advanced { get; }
    /// <summary>The SETTINGS page: OTA's own preferences as tabs — Presets / Hotkeys / Theme / System /
    /// Drivers / Dev — split out of ADVANCED into their own page.</summary>
    public SettingsViewModel Settings { get; }
    public TroubleshootingViewModel Troubleshooting { get; }

    public StartupViewModel Startup { get; } = new();
    /// <summary>The DEVELOPER content, hosted as the SETTINGS → Dev tab. Assigned in the constructor (not a field
    /// initializer) so its break-config commands can reach the session's settings coordinator + device data.</summary>
    public DeveloperViewModel Developer { get; }
    public ThemeViewModel Theme { get; } = new();
    /// <summary>The SETTINGS → Shortcut tab (create a Start-menu shortcut; Windows-only).</summary>
    public ShortcutViewModel Shortcut { get; } = new();
    public DesktopEntryViewModel DesktopEntry { get; } = new();

    /// <summary>Tablets list + supported-tablets link, now rendered as a section of Home (the standalone
    /// Tablets page was merged in). Populated by <see cref="RebuildTablets"/> on each data load.</summary>
    public TabletsOverviewViewModel TabletsOverview { get; }

    /// <summary>The single TABLET page (#542): one page in the page menu, hosting a switcher dropdown over
    /// the selected tablet's detail view. Replaces the old per-tablet nav children. Its tablet list +
    /// default selection are refreshed by <see cref="RebuildTablets"/> on each data load.</summary>
    public TabletPageViewModel TabletPage { get; }

    /// <summary>The PEN page (#pen-split): the pen settings (basics · pressure) split out of the
    /// tablet page into their own top-level section. Same switcher/selection as the tablet page and shares
    /// the per-tablet detail cache, so both edit the same tablet VM. Refreshed by <see cref="RebuildTablets"/>.</summary>

    // The active page is the VM instance itself (typed navigation, #15). The content host
    // resolves it to a view via DataTemplates keyed by VM type, so there's no page-name string,
    // no view-lookup converter, and no per-view DataContext re-point.
    [ObservableProperty] private ObservableObject? _currentPage;

    /// <summary>Pages that manage their own scrolling get the outer content ScrollViewer <c>Disabled</c>,
    /// which bounds them to the viewport so their inner scroll engages and their fixed chrome stops
    /// scrolling away: the tablet detail page (fixed header + per-tab scroll, #507), and the ADVANCED
    /// <c>Console</c> tab (fixed toolbar + an internally-scrolling log list, so it never shows dual
    /// scrollbars). Every other page is plain content and uses the outer scroll (<c>Auto</c>).</summary>
    public Avalonia.Controls.Primitives.ScrollBarVisibility ContentScrollBarVisibility =>
        CurrentPage is TabletPageViewModel or TabletDetailViewModel
        || (CurrentPage is AdvancedViewModel adv && adv.SelectedTab == Domain.AdvancedTab.Console)
            ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
            : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;

    /// <summary>The whole page menu as one ordered, data-driven list (Zune Phase 0.2): HOME ·
    /// TABLET · PEN · SCRIBBLE · SETTINGS · ADVANCED. Each entry has a label, its target page, a selection
    /// flag the page menu highlights (synced in <see cref="OnCurrentPageChanged"/>), and a visibility flag.
    /// Modelling every entry identically — not just the middle ones — lets the shell swap the page menu
    /// for a horizontal wordmark bar without special-casing any node.</summary>
    public ObservableCollection<NavLeafViewModel> NavSections { get; } = new();

    public TabletNoticesViewModel TabletNotices { get; } = new(AppSettings.Get, AppSettings.Set);

    // Notices describe changes in the bundled driver, so only the app's own driver may trigger them:
    // a separately installed OpenTabletDriver can report the same tablets with its old behaviour.
    private void RefreshTabletNotices() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        TabletNotices.Refresh(_session.IsAppOwnedDaemon ? _session.DetectedTablets.Select(t => t.Name) : []);
        // Version 23 BETA: the Status light setting only while an Intuos4 is connected.
        Startup.ShowStatusLight = Intuos4StatusLed.AnyIntuos4(_session.DetectedTablets.Select(t => t.Name));
        Startup.ShowOledLabels = Intuos4Oled.AnyOledTablet(_session.DetectedTablets.Select(t => t.Name));
    });

    public MainViewModel()
    {
        var daemonLifecycle = new DaemonLifecycleService();
        _session = new AppSession(
            OtdSession.Create(AppLogBridge.Instance, daemonLifecycle),
            daemonLifecycle);
        var dialogs = new DialogService(_session);
        _dialogs = dialogs;
        _session.ResolveUnsavedChanges = ResolveUnsavedSettingsAsync;
        AppUpdateState.Shared.PrepareForOlderVersion = PrepareRingsForOlderVersionAsync;
        // Digital Groceries (2 Nov): thank donors while an app update downloads.
        Views.UpdatePromptWindow.WireDownloadNote(AppUpdateState.Shared);

        // Stopping or restarting a daemon this app didn't start asks first (#613, option 2). Wired here
        // rather than injected because DialogService is built FROM the session, so it cannot be a
        // constructor argument to it. Naming the path matters more than naming the act: "an external
        // daemon" is abstract, the exe it is running is the thing the user recognises.
        _session.ConfirmForeignDaemonAction = verb =>
        {
            var known = !string.IsNullOrEmpty(_session.DaemonSourcePath);

            // Two different situations, and claiming the first when we're in the second asserts something
            // OTA cannot know. The daemon is single-instance, so an unreadable path is not ambiguity about
            // which one — it is a process OTA can't see into (another user, or elevated).
            var subject = known
                ? $"Tablet App for Mac didn't build the OpenTabletDriver that's running:\n\n{_session.DaemonSourcePath}"
                : "Tablet App for Mac can't read where the running OpenTabletDriver lives.";

            // Restart is the sharper one: it doesn't just stop that daemon, it starts one in its place.
            // Which one is not a guess. AppSession pins the executable it first connected to, and restart
            // relaunches exactly that; only when the path could not be read does it fall back to OTA's own
            // copy. Saying "whichever OpenTabletArtist finds" was true of the old four-tier ladder and is
            // now wrong in the case the artist is most likely to be in (#936).
            var consequence = verb == "restart"
                ? known
                    ? "Restarting stops it and starts the same one again."
                    // "which is not the one running now" claims to know what is running, and this is
                    // the branch where OTA could not read that. May, not is.
                    : "Restarting stops it, then starts the OpenTabletDriver this app ships, "
                      + "which may be a different copy."
                : "Stopping it affects anything else using it.";

            // Off Windows there's no pipe-to-process lookup, so Stop can only stop them all.
            var breadth = !OperatingSystem.IsWindows() && verb == "stop"
                ? "\n\nThis stops every tablet driver running, not just one."
                : "";

            return dialogs.ShowConfirmAsync(
                verb == "restart" ? "Restart the driver?" : "Stop this driver?",
                $"{subject}\n\n{consequence}{breadth}");
        };
        TabletsOverview = new TabletsOverviewViewModel();

        // Conflicting-driver detection (#245), shared by the Driver cleanup page and the Home alert.
        _conflicts = new DriverConflictMonitor(_session.Daemon, _session);

        // Health-check catalog (#317): shared source of the "Needs attention" issues for Home + pages.
        // Takes the conflict monitor too so a conflicting driver surfaces as a health issue.
        _health = new HealthService(_session, _session, _conflicts);
        _watchdog = new UsageWatchdogService(_session);   // CPU/memory watchdog (user report 24 Dec 2026)

        // First-detection auto-mapping (#362): map a brand-new tablet to the primary display so it
        // doesn't span every monitor out of the box. Only ever acts once per tablet (persisted).
        _autoMapper = new TabletAutoMapper(_session);

        // Windows Ink auto-setup: install the plugin if missing and switch tablets to Windows Ink
        // (once VMulti is functional), so the user never has to configure Windows Ink themselves.
        _winInkAutoSetup = new WindowsInkAutoSetup(_session);

        // Global hotkeys (#320, #89): one shared hotkey window; the profile-switch manager and the
        // monitor-cycle manager each register their own chords on it and filter presses by their ids.
        _globalHotkeys = new GlobalHotkeyService();
        _profileSwitch = new ProfileSwitchService(_session, _presetStore, () => _session.PresetDirectory);
        _profileSwitch.BeforeReplaceAsync = restoring => restoring
            ? ConfirmRevertAsync() : ResolveUnsavedSettingsAsync();
        RefreshDefaultButtons();
        _session.SettingsReplaced += RefreshDefaultButtons;
        _session.PropertyChanged += OnSessionPropertyChangedForDefaults;
        // V28 #80 Option A (Digital Groceries 16 Nov): save every change by itself, like the Wacom app.
        _autoSaveTimer = new Avalonia.Threading.DispatcherTimer { Interval = AutoSave.Delay };
        _autoSaveTimer.Tick += OnAutoSaveTick;
        _autoSaveGate.Observe(_session.SaveState);
        AutoSave.Changed += OnAutoSaveSwitched;
        _profileHotkeys = new ProfileHotkeyManager(_globalHotkeys, _profileSwitch);
        _monitorCycle = new MonitorCycleService(_session, _session);
        _monitorHotkeys = new MonitorCycleHotkeys(_globalHotkeys, _monitorCycle);
        // Application-row focus-apply (bindings only). macOS only; no-op elsewhere.
        // Tip-down comes from the daemon DeviceReport stream (PenBusySampler), same contact
        // rule as RingGestureGate.PenBusy, so SetSettings is deferred mid-stroke.
        if (OperatingSystem.IsMacOS())
        {
            _penBusy = new PenBusySampler(_session.Daemon);
            _penBusy.Start();
            _perAppBindings = new PerAppBindingRuntime(
                _session, () => _session.ActiveTabletName, tipDown: () =>
                {
                    _penBusy.Kick(); // re-arm debug if another page turned it off
                    return _penBusy.TipDown;
                });
        }
        else
        {
            _penBusy = null;
            _perAppBindings = null;
        }
        PerAppBindingRuntime.Shared = _perAppBindings;
        _perAppBindings?.Start();
        // Page VMs depend on the session through its role interfaces and on IDialogService,
        // and self-subscribe to the session's data load / connection state.
        DriverCleanup = new DriverCleanupViewModel(dialogs, _conflicts);
        Configs = new CustomTabletConfigsViewModel(dialogs,
            new ConfigurationsDirectoryProvider(() => _session.ConfigurationDirectory));
        Presets = new PresetsViewModel(_presetStore, _session, _session, dialogs, _profileHotkeys, _profileSwitch);
        Hotkeys = new HotkeysViewModel(_profileHotkeys, _monitorHotkeys, dialogs, _session);
        Diagnostics = new DiagnosticsViewModel(_session.Daemon, _session, _session);
        WindowsInk = new WindowsInkViewModel(_session, dialogs, _health);
        VMulti = new VMultiViewModel(dialogs, _health);
        // Shared daemon status/control surface for the Home problem card + the Daemon tab.
        _daemonStatus = new DaemonStatusViewModel(_session, () => OpenAdvancedTab(AdvancedTab.Daemon));
        Dashboard = new DashboardViewModel(_session, _daemonStatus, dialogs, NavigateToTabletByName, _health, TabletsOverview,
            () => OpenSettingsTab(SettingsTab.Drivers),  // Driver Cleanup has its own pivot (#drivers-tab)
            () => OpenAdvancedTab(AdvancedTab.Plugins),  // Windows Ink → Plugins pivot (#winink-to-plugins)
            () => OpenSettingsTab(SettingsTab.Drivers),  // VMulti → SETTINGS → DRIVERS (#vmulti-to-drivers)
            () => OpenAdvancedTab(AdvancedTab.CustomTabletConfigs));  // pen links → Tablet › Pen (R14: no PEN page)
        Test = new TestViewModel(_session.Daemon, _session, () => _session.DaemonVersion,
            showRecordingReview: dialogs.ShowRecordingReviewAsync,
            showRecordingProblem: message => dialogs.ShowMessageAsync("Can't record", message),
            applyProfile: _session.ApplyProfileAsync);
        Log = new LogViewModel(_session.Daemon, _session);
        // Windows Ink moved to PLUGINS from the pivot now called VMULTI, so it is handed to that page —
        // and only
        // on Windows, since PLUGINS (unlike DRIVERS) is not filtered off other platforms.
        Plugins = new PluginsViewModel(_session, _session,
            OperatingSystem.IsWindows() ? WindowsInk : null);
        Daemon = new DaemonViewModel(_daemonStatus, _health);
        // Developer page: its "introduce a real config error" commands act on the live tablet settings.
        Developer = new DeveloperViewModel(_session, _session);

        // The ADVANCED page groups OpenTabletDriver's own surfaces behind one page-menu entry, with
        // its own tab menu, like the tablet page. It shares the sub-view models built above.
        Advanced = new AdvancedViewModel(Daemon, Configs, Diagnostics, Log, Plugins);
        // The Console tab manages its own scroll, so the outer scroll toggles as the ADVANCED tab changes
        // (not just when the top-level page changes) — re-evaluate ContentScrollBarVisibility on tab switch.
        Advanced.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AdvancedViewModel.SelectedTab))
                OnPropertyChanged(nameof(ContentScrollBarVisibility));
        };
        // The SETTINGS page holds OTA's own preferences as tabs, sharing the same VM instances,
        // under its own page-menu entry in front of ADVANCED. Presets (#571) and Developer
        // (#572) are folded in as tabs.
        _statusLed = new Intuos4StatusLed(_session.Daemon, _session);
        Startup.StatusLedChanged = _statusLed.SettingChangedAsync;
        // Mark Wilczenski, PTH-651: the four Touch Ring lights follow the ring mode.
        _ringLeds = new IntuosProRingLeds(_session.Daemon, _session);
        ScreenMasks.Publish();
        // #7 / #18: the words on the Intuos4 ExpressKey screens follow the live bindings (edits, per-app, per-pen).
        _oledLabels = new Intuos4OledLabels(_session.Daemon, _session,
            name => _session.CurrentSettings?.Profiles.FirstOrDefault(p => p.Tablet == name));
        Startup.OledLabelsChanged = _oledLabels.RefreshAsync;
        _oledTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _oledTimer.Tick += (_, _) => { if (Startup.ShowOledLabels) _ = _oledLabels.RefreshAsync(); };
        _oledTimer.Start();
        Startup.Backup = new BackupViewModel(() => _session.ActiveTabletName,
            async () => { if (_session.IsConnected) await _session.RestartDaemonCommand.ExecuteAsync(null); },
            ResolveUnsavedBeforeImportAsync);
        Diagnostics.ConflictLabels = () => _conflicts.Drivers.Select(d => d.Name).ToList();
        Diagnostics.DaemonVersion = () => _session.DaemonVersion;
        Startup.Backup.Diagnostics = Diagnostics;
        // V33 #308: offer a file's settings to the chosen tablet when it has the same buttons and ring. The chosen tablet is the one
        // the app shows (it may not be plugged in), not the driver's active one (always a connected tablet).
        Startup.Backup.ChosenTablet = () => TabletPage.SelectedTablet?.Name ?? _session.ActiveTabletName;
        // V33 #312/#313: the radial pop-up shows the slices of the application under the pen; over this app, of the one chosen in the
        // Application row of the tablet the pen works on.
        RadialMenuForApp.Tablet = () => _session.ActiveTabletName;
        RadialMenuForApp.AllBindings = () => _session.ActiveTabletName is { } t ? PerAppBindingRuntime.StashedAllBindings(t) : null;
        RadialMenuForApp.ChosenApp = () =>
            TabletPage.Content is { } page && string.Equals(page.TabletName, _session.ActiveTabletName, StringComparison.OrdinalIgnoreCase)
                ? page.SelectedAppBundleId : null;
        Startup.Backup.AskUseSimilar = (source, target) => _dialogs.ShowChoiceAsync(
            Localizer.Te("backup.import.similar_title", "Use these settings for your tablet?"),
            Localizer.Te("backup.import.similar_text",
                    "This file has settings for {source}, which has the same buttons and Touch Ring as your {target}. Use its buttons, Touch Ring and pen buttons for your {target} too? Its area and pen feel stay as they are.")
                .Replace("{source}", source).Replace("{target}", target),
            Localizer.Te("backup.import.similar_yes", "Use them"), Localizer.Te("backup.import.similar_no", "No, import as it is"));
        Troubleshooting = new TroubleshootingViewModel(_session, Diagnostics,
            () => _conflicts.Drivers.Select(d => d.Name).ToList());
        Settings = new SettingsViewModel(Startup, Hotkeys, Theme, Shortcut, DesktopEntry, DriverCleanup,
            VMulti, Presets, Developer, Troubleshooting);
        Services.HelpFixes.Run = HelpFix;   // V30 #200 B5: the manual's "Something doesn't work?" buttons

        // The single TABLET page (#542): a switcher dropdown over the selected tablet's headerless detail
        // view. It resolves detail VMs through the shell (which owns the per-tablet cache + daemon plumbing).
        // Its switcher is linked to the app-wide active tablet (IDeviceData.ActiveTabletName), so the TABLET,
        // PEN, and SCRIBBLE dropdowns all share one selection: picking a tablet here sets the active tablet,
        // and the default follows it. SyncPagesToActiveTablet pushes external changes back (see below).
        TabletPage = new TabletPageViewModel(ResolveTabletDetail,
            getLastUsed: () => _session.ActiveTabletName,
            setLastUsed: name => _session.SetActiveTablet(name));
        // TASKS #76: set a tablet up before it is plugged in, from the no-tablet page and from Home.
        TabletPage.ChooseTabletCommand = ChooseTabletCommand;
        Dashboard.ChooseTabletCommand = ChooseTabletCommand;
        // V33 #309: Home's yellow name follows the tablet the Tablet page is on.
        TabletPage.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TabletPageViewModel.SelectedTablet)) MarkSelectedTablet(); };

        // The whole top-level nav as one ordered list (Zune Phase 0.2). Presets live in
        // SETTINGS tabs (#571). Selection is synced in OnCurrentPageChanged. TABLET's page carries a
        // placeholder when no tablet is known; SETTINGS + ADVANCED each open a tabbed page.
        NavSections.Add(new NavLeafViewModel(Services.Localizer.T("nav.home"), Dashboard));
        NavSections.Add(new NavLeafViewModel(Services.Localizer.T("nav.tablet"), TabletPage));
        NavSections.Add(new NavLeafViewModel(Services.Localizer.T("nav.scribble"), Test));
        NavSections.Add(new NavLeafViewModel(Services.Localizer.T("nav.settings"), Settings));
        NavSections.Add(new NavLeafViewModel(Services.Localizer.T("nav.advanced"), Advanced));
        Services.Localizer.LanguageChanged += RefreshNavLabels;

        // Keep the TABLET + PEN switchers pointed at the app-wide active tablet, so all three tablet
        // switchers (incl. SCRIBBLE, which drives it directly) stay linked when it changes from anywhere
        // (another switcher, the tray, or auto-selection on connect).
        _session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IDeviceData.ActiveTabletName))
                SyncPagesToActiveTablet();
        };

        // Build the per-tablet nav children now and on every data load (tablets connect/pair/forget).
        _session.DataLoaded += RebuildTablets;
        // Then reconcile any open tablet page with the freshly-loaded settings so an external edit
        // (e.g. via the OTD UX) is picked up. Subscribed after RebuildTablets so it runs on survivors.
        _session.DataLoaded += ReconcileOpenTabletDetails;
        // Update notices for the connected tablets (shown in the window until dismissed).
        _session.DataLoaded += RefreshTabletNotices;
        // PR #38 item 6: a PTH-651 gets its touch trackpad filter live straight after the update.
        _session.DataLoaded += () => Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            try { await AutoApplyTouchTrackpadAsync(); }
            catch (Exception ex) { AppLog.Warn("Couldn't switch on the touch trackpad.", ex); }
        });
        _session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(IDeviceData.DetectedTablets) or nameof(AppSession.Ownership)) RefreshTabletNotices();
        };
        // Version 25: All displays is a remembered choice; follow today's desktop (and save it) whenever settings
        // load or are saved, without waiting for the Tablet page to be opened.
        // R11 first: bring back unsaved changes kept at the last system quit, once, as unsaved — and only then
        // re-fit (the re-fit saves, and a save before the restore would delete that snapshot).
        _session.DataLoaded += () => Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            try { await _session.RestoreUnsavedSnapshotOnceAsync(); }
            catch (Exception ex) { AppLog.Warn("Couldn't restore unsaved changes from before shutdown.", ex); }
            RefitAllDisplaysQuietly();
        });
        ReportPendingInputTo(_session);

        // A different OpenTabletDriver answering means every open editor is looking at another machine's
        // settings. Editors are cached by tablet name, so one survives a replacement that happens to
        // expose the same name -- and a change it was holding belonged to the daemon that has gone
        // (#905).
        _session.SettingsReplaced += ResetEditorInput;
        _session.PropertyChanged += (_, _) => OnPropertyChanged(nameof(PageInputEnabled));
        RebuildTablets();

        CurrentPage = Dashboard;

        _ = InitAsync();
    }

    private async Task InitAsync()
    {
        // Auto-start the daemon if needed and begin connecting (session owns connect + polling).
        await _session.StartAndConnectAsync();
    }

    [RelayCommand]
    private void Navigate(object page) => CurrentPage = page as ObservableObject;

    void RefreshNavLabels()
    {
        if (NavSections.Count < 5) return;
        NavSections[0].Label = Services.Localizer.T("nav.home");
        NavSections[1].Label = Services.Localizer.T("nav.tablet");
        NavSections[2].Label = Services.Localizer.T("nav.scribble");
        NavSections[3].Label = Services.Localizer.T("nav.settings");
        NavSections[4].Label = Services.Localizer.T("nav.advanced");
        Settings.RefreshLocalizedLabels();
        Advanced.RefreshLocalizedLabels();
        RebuildTablets(); // CONNECTED / last-seen lines use Localizer
    }

    /// <summary>Open the ADVANCED tabbed page on a specific tab — the deep-link target for health-issue
    /// "Fix" buttons (Windows Ink, VMulti, Driver Cleanup) and the Home daemon card's "Open daemon page".</summary>
    private void OpenAdvancedTab(AdvancedTab tab)
    {
        Advanced.SelectedTab = tab;
        Navigate(Advanced);
    }

    /// <summary>Open the SETTINGS tabbed page on a specific tab (the command-palette deep-link target).</summary>
    /// <summary>App menu › About: Home shows the version, credits and links (no popup).</summary>
    public void ShowAbout() => CurrentPage = Dashboard;

    /// <summary>Settings › System, where the backup card shows previews and results.</summary>
    public void ShowSettingsBackup() => OpenSettingsTab(SettingsTab.System);

    /// <summary>The backup card (Settings › System).</summary>
    public BackupViewModel? Backup => Startup.Backup;

    /// <summary>A .tabletsettings file opened from Finder: go to Settings › System and apply it at once (V33 #285).</summary>
    public void OpenSettingsFile(string path)
    {
        ShowSettingsBackup();
        if (Startup.Backup is { } backup) _ = backup.ImportFileAsync(path);
    }

    /// <summary>V33 #307 (Digital Groceries 3 Dec 2026): a file dropped on the window. A settings file is imported as one opened from Finder;
    /// any other file is not touched, and Settings › System says it isn't a settings file.</summary>
    public void DropFile(string path)
    {
        if (path.EndsWith("." + SettingsBundle.Extension, StringComparison.OrdinalIgnoreCase)) { OpenSettingsFile(path); return; }
        ShowSettingsBackup();
        Startup.Backup?.NotASettingsFile(path);
    }

    private void OpenSettingsTab(SettingsTab tab)
    {
        Settings.SelectedTab = tab;
        Navigate(Settings);
    }

    /// <summary>The ordered set of pages the "screenshot all pages" developer aid visits (#437): Home,
    /// every visible root nav leaf, and each ADVANCED sub-tab. Each entry is a filename slug + the action
    /// that navigates to it; the caller renders after each and restores the original page.</summary>
    public IReadOnlyList<(string Slug, Action Navigate)> ScreenshotTargets()
    {
        var list = new List<(string, Action)> { ("home", () => CurrentPage = Dashboard) };
        // Each tablet, shown by selecting it on the single TABLET page.
        foreach (var choice in TabletPage.Tablets)
        {
            var name = choice.Name;
            list.Add(($"tablet-{Slugify(name)}", () => NavigateToTabletByName(name)));
        }
        // The simple leaf sections (Scribble) — Home, Tablet, Settings, and Advanced are captured
        // separately above/below (Home explicitly, each tablet via the switcher, Settings/Advanced by tab).
        foreach (var leaf in NavSections.Where(l => l.IsVisible
                     && !ReferenceEquals(l.Page, Dashboard) && !ReferenceEquals(l.Page, TabletPage)
                     && !ReferenceEquals(l.Page, Settings) && !ReferenceEquals(l.Page, Advanced)))
        {
            var page = leaf.Page;
            list.Add((Slugify(leaf.Label), () => CurrentPage = page));
        }
        // Capture the visible tabs only.
        foreach (var tab in Advanced.Tabs.Where(t => t.IsVisible))
        {
            var t = tab.Tab;
            list.Add(($"advanced-{Slugify(t.ToString())}", () => OpenAdvancedTab(t)));
        }
        foreach (var tab in Settings.Tabs.Where(t => t.IsVisible))
        {
            var t = tab.Tab;
            list.Add(($"settings-{Slugify(t.ToString())}", () => OpenSettingsTab(t)));
        }
        return list;
    }

    private static string Slugify(string s) => s.ToLowerInvariant().Replace(' ', '-');

    /// <summary>Resolve (lazily creating + caching) a tablet's detail VM by name for the TABLET page host
    /// (#542). Returns null if no such profile exists. The VM is headerless — the page owns the header.</summary>
    private TabletDetailViewModel? ResolveTabletDetail(string name)
    {
        if (!_tabletDetails.TryGetValue(name, out var vm))
        {
            vm = _dialogs.CreateTabletDetail(name, () => ForgetTabletByNameAsync(name),
                () => OpenAdvancedTab(AdvancedTab.CustomTabletConfigs));
            if (vm == null) return null;
            _tabletDetails[name] = vm;
        }
        vm.ShowHeader = false;
        return vm;
    }

    /// <summary>The radial menu's pencil and restore (TASKS #54): change the menu held by the radial-menu buttons of
    /// whichever tablet has it, and save at once. False when no tablet's current table holds <paramref name="oldJson"/>.</summary>
    public async Task<bool> ReplaceRadialMenuAsync(string oldJson, string newJson)
    {
        bool any = false;
        foreach (var choice in TabletPage.Tablets.ToList())
        {
            var vm = ResolveTabletDetail(choice.Name);
            if (vm != null && await vm.ReplaceRadialMenuAsync(oldJson, newJson)) any = true;
        }
        return any;
    }

    /// <summary>Re-enumerate monitors on every cached tablet detail VM. Quiet login builds those VMs
    /// before <c>desktop.MainWindow</c> is set, so the first Enumerate is empty; call this after the
    /// window is shown so Tablet › Mapping gets the arrangement.</summary>
    public void RefreshTabletDisplays()
    {
        foreach (var vm in _tabletDetails.Values)
            if (vm.RefreshDisplaysCommand.CanExecute(null))
                vm.RefreshDisplaysCommand.Execute(null);
    }

    /// <summary>V30 #200 B5: a "Something doesn't work?" button in the manual. Keys and ring open the active tablet's page
    /// (opening it gives a never-set ring its factory modes, #190); driver restarts the tablet driver.</summary>
    internal void HelpFix(string action)
    {
        switch (action)
        {
            case "keys":
            case "ring":
                var tab = action == "keys" ? TabletDetailTab.ExpressKeys : TabletDetailTab.Wheels;
                if (HelpFixTablet() is { } name) NavigateToTabletByName(name, tab);
                else CurrentPage = TabletPage;
                break;
            case "driver":
                _ = _session.RestartDaemonCommand.ExecuteAsync(null);
                break;
        }
    }

    /// <summary>The tablet the help buttons open: the one shown on the TABLET page, else the first connected one, else the first known.</summary>
    private string? HelpFixTablet() =>
        TabletPage.SelectedTablet?.Name
        ?? TabletsOverview.Tablets.FirstOrDefault(t => t.IsDetected)?.Name
        ?? TabletsOverview.Tablets.FirstOrDefault()?.Name;

    /// <summary>Open the TABLET page on a specific tablet (the Home cards, a health-issue "Fix" deep-link),
    /// optionally deep-linking to one of its tabs.</summary>
    private void NavigateToTabletByName(string name, TabletDetailTab? tab = null)
    {
        TabletPage.Select(name, tab);
        CurrentPage = TabletPage;
    }

    /// <summary>TASKS #76: pick a model (or the sample tablet), create and save its settings, open its page.</summary>
    [RelayCommand]
    private async Task ChooseTablet()
    {
        var name = await _dialogs.ShowChooseTabletAsync();
        if (string.IsNullOrWhiteSpace(name)) return;
        var problem = await _session.SetUpTabletBeforeConnectingAsync(name);
        if (problem != null)
        {
            await _dialogs.ShowMessageAsync(Localizer.Te("choose.title", "Choose your tablet"), problem);
            return;
        }
        ActionConfirmation.Show("confirm.tablet_set_up", "Tablet set up");
        var added = _session.Profiles.FirstOrDefault(p => string.Equals(p.Profile.Tablet, name, StringComparison.OrdinalIgnoreCase));
        NavigateToTabletByName(added?.Profile.Tablet ?? name);
    }

    private async Task ForgetTabletByNameAsync(string name)
    {
        // A connected tablet can't truly be removed: the daemon regenerates a default profile for any
        // detected device (ProfileCollection.GetProfile → Generate), so forgetting it clears its saved
        // settings and it comes back at defaults — it stays in the list. A remembered (disconnected)
        // tablet is removed outright. Word the confirm to match either case (#575).
        bool connected = _session.DetectedTablets.Any(d => d.Name == name);
        // V30 build 3: the Forget button is now on Home's card itself, so its question speaks the app's language too.
        var (title, message, yes) = connected
            ? (Localizer.Te("home.reset.title", "Reset this tablet?"),
               Localizer.Te("home.reset.body", "\"{name}\" is connected, so this clears its saved settings and returns it to defaults; " +
                   "it stays in your list. This can't be undone.").Replace("{name}", name),
               Localizer.Te("home.reset.yes", "Reset"))
            : (Localizer.Te("home.forget.title", "Forget this tablet?"),
               Localizer.Te("home.forget.body", "\"{name}\" and its saved settings will be removed from your list. This can't be undone.")
                   .Replace("{name}", name),
               Localizer.Te("home.forget.yes", "Forget"));
        if (!await _dialogs.ShowConfirmAsync(title, message, yes, Localizer.Te("app.cancel", "Cancel"), cancelIsDefault: true))
            return;

        // V32 (TASKS #265): the app's own notes for this tablet go too (button order and the "Set up your buttons?" mark,
        // ring modes, keys turned Off, display choices ...), and the open page for it is built again from scratch, so
        // nothing of the old settings is left on screen.
        TabletAppNotes.Forget(name);
        if (_tabletDetails.TryGetValue(name, out var page))
        {
            page.Dispose();
            _tabletDetails.Remove(name);
        }

        var settings = _session.CurrentSettings;
        var profile = settings?.Profiles.FirstOrDefault(p => p.Tablet == name);
        // V32 (Digital Groceries' test of build 1, 1 Dec 2026): after Reset the footer said "Unsaved changes", so quitting
        // without Save brought the old settings back, though the question says "This can't be undone". The reset is now
        // saved at once - unless other changes were not saved yet (V28 #76 rule: never save those with it; Save keeps all).
        var otherUnsaved = _session.HasUnsavedChanges;
        if (settings != null && profile != null)
        {
            settings.Profiles.Remove(profile);
            // Reload rebuilds the list + prunes the VM; the TABLET page reselects a survivor (or shows the
            // no-tablet placeholder) in RebuildTablets.
            await _session.ApplySettingsAsync(settings);
            // V32 (TASKS #265, Digital Groceries' test of Version 31, 1 Dec 2026): for a CONNECTED tablet the driver makes a
            // fresh default profile itself as soon as ours is gone, and the app then saw "Something changed the driver's
            // settings" and paused all editing - though the change was the user's own Reset. The user has just agreed to
            // lose this tablet's settings, so the driver's fresh defaults are taken in at once (what "Reload settings" does).
            if (connected)
            {
                for (int i = 0; i < 20 && !_session.SettingsPaused; i++) await Task.Delay(250);
                if (_session.SettingsPaused && !_session.SettingsBusy)
                {
                    AppLog.Info($"Reset {name}: the driver made its default profile; taking it in (no 'Editing paused').");
                    _session.SettingsBusy = true;
                    try { ResetEditorInput(); await _session.ReloadSettingsAsync(); }
                    finally { _session.SettingsBusy = false; }
                }
            }
            if (otherUnsaved)
                AppLog.Info($"Reset {name}: not saved yet, because other changes were not saved yet; Save keeps them all.");
            else if (_session.HasUnsavedChanges && !await _session.SaveSettingsAsync())
                AppLog.Warn($"Reset {name}: the reset works now but couldn't be saved; Save on the footer keeps it.");
            else
                AppLog.Info($"Reset {name}: saved.");
        }
        TabletPage.ReloadContent(name);
    }

    /// <summary>Reconcile the TABLET page's switcher list + cached page VMs with the session's tablets.</summary>
    /// <summary>Version 25: re-fit remembered All displays mappings (start, settings load/save, display change).</summary>
    public async void RefitAllDisplaysQuietly()
    {
        try { await _session.RefitRememberedAllDisplaysAsync(); }
        catch (Exception ex) { AppLog.Warn("Couldn't re-fit the All displays mapping.", ex); }
    }

    /// <summary>V30 #200 B2: ExpressKeys of All's table with nothing on them (a key the user turned Off is not counted).</summary>
    internal static int KeysNotSetUp(OpenTabletDriver.Desktop.Profiles.Profile profile)
    {
        try
        {
            var stores = profile.BindingSettings?.AuxButtons;
            if (stores == null) return 0;
            var off = AuxKeyOffStore.Load(AuxKeyOffStore.ScopeKey(profile.Tablet ?? ""));
            int n = 0;
            for (int i = 0; i < stores.Count; i++)
            {
                if (!AuxKeyOffStore.IsOn(off, i + 1)) continue;
                var b = AuxKeyBinding.ReadBinding(AuxKeyOffStore.Shown(stores, off, i + 1));
                if (b != null && !b.IsBound) n++;
            }
            return n;
        }
        catch (Exception ex) { AppLog.Debug("Home: couldn't count the ExpressKeys that are not set up.", ex); return 0; }
    }

    /// <summary>V33 #309: Home shows which tablet the Tablet page is on (its name in yellow).</summary>
    internal void MarkSelectedTablet()
    {
        var shown = TabletPage.SelectedTablet?.Name;
        foreach (var t in TabletsOverview.Tablets)
            t.IsSelected = shown != null && string.Equals(t.Name, shown, StringComparison.OrdinalIgnoreCase);
    }

    private void RebuildTablets()
    {
        var ordered = _session.Profiles
            .OrderByDescending(p => p.IsDetected)
            .ThenByDescending(p => p.LastSeen ?? DateTime.MinValue)
            .ThenBy(p => p.Tablet, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var names = new HashSet<string>(ordered.Select(p => p.Tablet), StringComparer.OrdinalIgnoreCase);

        // Drop cached detail VMs for tablets that are gone; the TABLET page reselects a survivor below.
        foreach (var key in _tabletDetails.Keys.Where(k => !names.Contains(k)).ToList())
        {
            _tabletDetails[key].Dispose();
            _tabletDetails.Remove(key);
        }

        // Rebuild the richer overview rows (Home cards, same order) — status, last-seen, navigable (#307).
        TabletsOverview.Tablets = ordered
            .Select((p, index) =>
            {
                var tablet = p.Tablet;
                return new TabletOverviewItemViewModel(tablet, p.IsDetected, p.StatusText,
                    p.StatusDetail,
                    () => NavigateToTabletByName(tablet),
                    () => ForgetTabletByNameAsync(tablet),
                    KeysNotSetUp(p.Profile),
                    () => NavigateToTabletByName(tablet, TabletDetailTab.ExpressKeys),
                    // V33 #279: "Add a new tablet" once, on the first card (the same for every tablet, so not repeated).
                    addTablet: index == 0 ? () => ChooseTabletCommand.ExecuteAsync(null) : null,
                    choose: () => TabletPage.Select(tablet));   // V33: one click chooses it, Home stays
            })
            .ToList();
        TabletsOverview.HasTablets = ordered.Count > 0;
        MarkSelectedTablet();   // V33 #309

        // Refresh the TABLET + PEN pages' switcher + default selection (first detected / last-used, #542).
        // Runs after the prune so a reselection resolves a fresh (surviving) detail VM.
        var choices = ordered.Select(p => (p.Tablet, p.IsDetected)).ToList();
        TabletPage.SetTablets(choices);
        // Both switchers now reflect the shared active tablet (e.g. after the daemon auto-selected one) —
        // but only where they have nothing valid selected. This runs on every ~15s poll, so it must fill
        // gaps, not overrule the user (#tablet-selection-sticks).
        SyncPagesToActiveTablet(force: false);
    }

    /// <summary>Point the TABLET + PEN switchers at the app-wide active tablet, keeping all three tablet
    /// switchers (incl. SCRIBBLE) linked. A no-op when they already match; suppresses re-persist so it
    /// doesn't loop back into <see cref="AppSession.SetActiveTablet"/>.
    ///
    /// <para><paramref name="force"/> distinguishes the two callers. When the active tablet genuinely
    /// CHANGED (the tray, another switcher, auto-select on connect) the pages must follow, so it forces.
    /// The periodic rebuild passes false: there it is only filling in a selection that is missing or
    /// stale, and must not overwrite one the user made. Forcing there was the bug behind "selecting a
    /// remembered tablet doesn't stick" — ActiveTabletName only ever names a CONNECTED tablet
    /// (SetActiveTablet ignores anything else, deliberately, so single-target flows can't point at a
    /// disconnected one), so re-asserting it every ~15s poll dragged the switcher off any tablet that
    /// was merely remembered, seconds after the user picked it.</para></summary>
    private void SyncPagesToActiveTablet(bool force = true)
    {
        if (_session.ActiveTabletName is not { } name) return;
        TabletPage.SyncSelection(name, force);
    }

    /// <summary>Drop debounced input before replacing the editable document.</summary>
    private void ResetEditorInput()
    {
        if (HasPendingInput)
            _session.DiscardedChangeNotice = "Pending local input was discarded when the settings workspace was replaced.";
        foreach (var editor in _tabletDetails.Values) editor.ResetPendingEdits();
    }

    private void ReconcileOpenTabletDetails() =>
        EditorReconciliation.Forward(_session.CurrentSettings, _tabletDetails);

    public AppSession SettingsSession => _session;
    public bool PageInputEnabled => !_session.SettingsBusy &&
        (CurrentPage is not (TabletPageViewModel or TabletDetailViewModel)
            || _session.CanEditSettings);

    private bool HasPendingInput => _tabletDetails.Values.Any(e => e.HasPendingEdits);

    /// <summary>
    /// Lets the session ask whether anything is half-edited before it adopts an outside change (#920).
    /// </summary>
    /// <remarks>
    /// Wired from here because this is where the cached editors are. The session cannot see them and the
    /// library is told nothing about them at all; the question "may local work be replaced" is the
    /// shell's to answer.
    /// </remarks>
    private void ReportPendingInputTo(AppSession session) =>
        session.HasPendingEditorInput = () => HasPendingInput;

    [RelayCommand]
    private Task UndoSettings() => _session.UndoSettingsAsync();

    [RelayCommand]
    private Task RedoSettings() => _session.RedoSettingsAsync();

    [RelayCommand]
    private async Task SaveSettings()
    {
        if (await SaveNowAsync())
            ActionConfirmation.Show("confirm.settings_saved", "Settings saved");
    }

    private async Task<bool> SaveNowAsync()
    {
        if (_session.SettingsBusy) return false;
        _session.SettingsBusy = true;
        try
        {
            foreach (var editor in _tabletDetails.Values.ToArray())
                await editor.FlushPendingEditsAsync();
            if (_perAppBindings is not null)
                await _perAppBindings.EnsureAllOnDaemonAsync();
            var saved = await _session.SaveSettingsAsync();
            // Save can leave live == disk while still differing from the user default (Digital Groceries: DCF 50→60).
            RefreshDefaultButtons();
            OnPropertyChanged(nameof(FooterStatusText));
            return saved;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Couldn't finish pending edits before saving.", ex);
            _session.SaveState = SettingsSaveState.ApplyFailed;
            return false;
        }
        finally { _session.SettingsBusy = false; }
    }

    [RelayCommand]
    private async Task RevertSettings()
    {
        if (await _profileSwitch.RestoreDefaultAsync())
            ActionConfirmation.Show("confirm.settings_reverted", "Settings reverted");
    }

    /// <summary>Persist the current settings document as the artist's own default (#22). Same scope as Save.</summary>
    [RelayCommand]
    private async Task SaveAsDefault()
    {
        if (_session.SettingsBusy || !_session.CanEditSettings) return;
        _session.SettingsBusy = true;
        try
        {
            foreach (var editor in _tabletDetails.Values.ToArray())
                await editor.FlushPendingEditsAsync();
            if (_perAppBindings is not null)
                await _perAppBindings.EnsureAllOnDaemonAsync();
            if (_session.CurrentSettings is not { } settings) return;
            UserDefaultSettings.Save(settings, _presetStore);
            // #38: keep the app's own switches (All buttons, Touch Ring, each key's and ring's Off…) with it.
            UserDefaultSettings.SaveAppState(TabletAppState.Snapshot(TabletsOf(settings)));
            RefreshDefaultButtons();
            ShowFooterFlash(Localizer.Te("save.default.saved", "Saved as your default"));
            AppLog.Info("Saved the current settings as the user default.");
        }
        catch (Exception ex)
        {
            AppLog.Warn("Couldn't save the user default.", ex);
            await _dialogs.ShowMessageAsync(
                Localizer.Te("save.default.failed_title", "Couldn't save as default"),
                Localizer.Te("save.default.failed_body", "The current settings could not be stored as your default. Try again after Save."));
        }
        finally { _session.SettingsBusy = false; }
    }

    /// <summary>Restore the artist's saved default, or factory settings when they never saved one (#22).</summary>
    [RelayCommand(CanExecute = nameof(CanRevertToDefault))]
    private async Task RevertToDefault()
    {
        if (_session.SettingsBusy || !_session.CanEditSettings || !CanRevertToDefault) return;
        if (_session.HasUnsavedChanges || HasPendingInput)
        {
            if (!await _dialogs.ShowConfirmAsync(
                Localizer.Te("save.default.revert_confirm_title", "Revert to default?"),
                Localizer.Te("save.default.revert_confirm_body",
                    "This replaces the current settings with your saved default (or the factory settings if you have not saved one) and saves them. Unsaved edits will be lost.")))
                return;
        }
        if (UserDefaultSettings.TryLoad(_presetStore, out var defaults) && defaults is not null)
        {
            _session.SettingsBusy = true;
            try
            {
                ResetEditorInput();
                var outcome = await _session.ApplySettingsAsync(defaults);
                if (!outcome.IsLive)
                {
                    AppLog.Warn($"User default did not reach the daemon ({outcome.Status}).");
                    return;
                }
                Services.ScreenMasks.SetRaw("");   // 19 Dec 2026: the default has no screen boxes (Undo brings them back)
                if (_session.CurrentSettings is { } live)
                    FactorySettingsMerge.SyncAllStashes(live);
                await _session.SaveSettingsAsync();
                // #38: put the app's own switches back as they were when the default was saved.
                if (UserDefaultSettings.TryLoadAppState(out var appState))
                    TabletAppState.Restore(appState, TabletsOf(defaults));
                ReconcileOpenTabletDetails();
                foreach (var editor in _tabletDetails.Values)
                {
                    editor.ReloadAppState();
                    editor.ResetPendingEdits();
                }
                RefreshDefaultButtons();
            }
            finally { _session.SettingsBusy = false; }
            return;
        }
        await RestoreFactoryCoreAsync();
    }

    /// <summary>Reset to the daemon's factory defaults after an explicit confirmation (#22).</summary>
    [RelayCommand]
    private async Task RestoreFactorySettings()
    {
        if (_session.SettingsBusy || !_session.CanEditSettings) return;
        if (!await _dialogs.ShowConfirmAsync(
            Localizer.Te("save.factory.confirm_title", "Restore factory settings?"),
            Localizer.Te("save.factory.confirm_body",
                "Your current settings will be replaced with the factory settings. "
                + "Your own saved default is kept, so you can still use Revert to default afterwards."),
            Localizer.Te("save.factory.confirm_action", "Restore Factory Settings"),
            Localizer.Te("app.cancel", "Cancel"),
            cancelIsDefault: true))
            return;
        await RestoreFactoryCoreAsync();
    }

    private async Task RestoreFactoryCoreAsync()
    {
        if (_session.SettingsBusy || !_session.CanEditSettings) return;
        ResetEditorInput();
        // Snapshot before the daemon wipe: ResetSettings only rebuilds connected tablets, so a
        // not-detected tablet's Double Click Fix would otherwise stay in the open editor / All stash.
        var before = _session.CurrentSettings is { } prior ? SettingsCodec.Clone(prior) : null;
        // Build 7 (Digital Groceries, 10 Nov 2026: "Restore factory settings ... stays to the custom value"): the session's
        // RestoreFactoryAsync holds SettingsBusy itself and refuses while it is already held, and this method used
        // to set it first, so every restore failed (app.log: "Factory restore failed (ApplyFailed)" three times).
        // Take the busy flag only after the session has finished its own part.
        var outcome = await _session.RestoreFactoryAsync();
        if (!outcome.IsRestored)
        {
            AppLog.Warn($"Factory restore failed ({outcome.Status}).");
            await _dialogs.ShowMessageAsync(
                Localizer.Te("save.factory.failed_title", "Couldn't restore factory settings"),
                Localizer.Te("save.factory.failed_body",
                    "Nothing was changed. Try again. If it fails again, restart the driver in Settings › Troubleshooting and try once more."));
            return;
        }
        _session.SettingsBusy = true;
        try
        {
            if (_session.CurrentSettings is not { } after)
            {
                AppLog.Warn("Factory restore returned no settings.");
                return;
            }
            var merged = FactorySettingsMerge.Apply(before, after);
            var applied = await _session.ApplySettingsAsync(merged);
            if (!applied.IsLive)
            {
                AppLog.Warn($"Factory settings did not reach the daemon ({applied.Status}).");
                return;
            }
            // Persist so Revert to saved does not undo the factory reset. Keeps the user-default file.
            if (!await _session.SaveSettingsAsync())
                AppLog.Warn("Factory settings are live but could not be saved to the driver file.");
            // #38: the app's own switches back to factory too (All buttons and Touch Ring On, no key or ring
            // Off, nothing put aside), so they match the factory bindings.
            TabletAppState.ResetToFactory(TabletsOf(merged));
            FloatingKeyboard.ResetToFactory();   // V29: 40% see-through, 150% size
            // V29 #129: the driver's factory mapping is the whole desktop (Wacom's default "Full" screen area too); remember it
            // as All displays so it follows monitor changes instead of being reported as "partly off-screen" later.
            var screens = DisplayEnumerator.Enumerate();
            foreach (var p in merged.Profiles)
                if (!string.IsNullOrEmpty(p.Tablet) && DisplayMappingApplier.IsAllDisplays(p, screens))
                    AppSettings.Set($"MapAllDisplays:{p.Tablet}", "1");
            RadialMenuOverlay.Enabled = true;   // TASKS #56: the radial menu is shown / on again with the factory bindings
            // Force every open tablet page to adopt the factory profile (including re-added ones).
            ReconcileOpenTabletDetails();
            foreach (var editor in _tabletDetails.Values)
            {
                editor.ReloadAppState();
                editor.ResetPendingEdits();
            }
            RefreshDefaultButtons();
            ShowFooterFlash(Localizer.Te("save.factory.done", "Restored factory settings"));
            AppLog.Info("Restored factory settings and saved them.");
        }
        finally { _session.SettingsBusy = false; }
    }

    private static IEnumerable<string> TabletsOf(OpenTabletDriver.Desktop.Settings settings) =>
        settings.Profiles.Select(p => p.Tablet ?? "");

    /// <summary>Brief confirmation in the footer status area; clears itself after a few seconds.</summary>
    private void ShowFooterFlash(string message)
    {
        FooterFlashMessage = message;
        var expected = message;
        Avalonia.Threading.DispatcherTimer.RunOnce(() =>
        {
            if (FooterFlashMessage == expected)
                FooterFlashMessage = "";
        }, TimeSpan.FromSeconds(3));
    }

    private void OnSessionPropertyChangedForDefaults(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppSession.SaveState))
        {
            _autoSaveGate.Observe(_session.SaveState);
            ScheduleAutoSave();
            OnPropertyChanged(nameof(ShowUnsavedHint));
        }
        if (e.PropertyName is nameof(AppSession.CanEditSettings) or nameof(AppSession.HasUnsavedChanges))
            RefreshDefaultButtons();
        if (e.PropertyName is nameof(AppSession.SaveStatusText) or nameof(AppSession.HasUnsavedChanges)
            or nameof(AppSession.CanEditSettings))
        {
            OnPropertyChanged(nameof(FooterStatusText));
            OnPropertyChanged(nameof(ShowUnsavedHint));
        }
    }

    // ---- V28 #80 Option A: auto-save -------------------------------------------------------------------------------
    private readonly Avalonia.Threading.DispatcherTimer _autoSaveTimer;
    private readonly AutoSaveGate _autoSaveGate = new();
    private bool _autoSaving;

    /// <summary>Unsaved state that isn't this session's own edits stays for the user's Save (see <see cref="AutoSaveGate"/>).</summary>
    private bool AutoSaveHeld => _autoSaveGate.Holds(UnsavedSnapshot.Exists(_session.SnapshotDirectory));

    /// <summary>Unsaved changes and auto-save on: save them a moment later (restarting the wait on every change, so a
    /// run of edits is one save).</summary>
    private void ScheduleAutoSave()
    {
        if (_disposed || !AutoSave.Enabled || _session.SaveState != SettingsSaveState.Unsaved) return;
        _autoSaveTimer.Stop();
        _autoSaveTimer.Start();
    }

    private void OnAutoSaveSwitched()
    {
        OnPropertyChanged(nameof(ShowUnsavedHint));
        ScheduleAutoSave();
    }

    private void OnAutoSaveTick(object? sender, EventArgs e)
    {
        _autoSaveTimer.Stop();
        if (_disposed || _autoSaving) return;
        // Not while settings are busy, a typed value isn't entered yet, editing isn't possible, or an application's
        // or extra pen's own settings are on the driver (Save would then have to swap All back in under that app).
        var blocked = _session.SettingsBusy || HasPendingInput || !_session.CanEditSettings
            || _perAppBindings?.OverlayLive == true;
        switch (AutoSave.Next(AutoSave.Enabled, _session.SaveState, blocked, AutoSaveHeld))
        {
            case AutoSave.Step.Wait: _autoSaveTimer.Start(); break;
            case AutoSave.Step.SaveNow: _ = AutoSaveNowAsync(); break;
        }
    }

    private async Task AutoSaveNowAsync()
    {
        _autoSaving = true;
        try
        {
            // Not through SaveNowAsync (the Save button): that marks settings busy, which disables the page and takes the
            // keyboard focus from a box being typed in, so its value would be entered half-typed (review before release).
            // Nothing needs entering or swapping back here: the tick only gets here with no pending input and no
            // application's or pen's settings on the driver. An edit made while this saves waits for it (SettingsWorkspace).
            var saved = await _session.SaveSettingsAsync();
            RefreshDefaultButtons();
            OnPropertyChanged(nameof(FooterStatusText));
            if (saved) AppLog.Info("Auto-save: changes saved.");
            else AppLog.Warn($"Auto-save: the changes could not be saved ({_session.SaveState}); the footer shows it and Save stays available.");
        }
        catch (Exception ex) { AppLog.Warn("Auto-save failed.", ex); }
        finally { _autoSaving = false; }
    }

    /// <summary>Refresh HasUserDefault / CanRevertToDefault / Revert-to-saved from disk + live settings.</summary>
    public void RefreshDefaultButtons()
    {
        HasUserDefault = UserDefaultSettings.Exists;
        var live = _session.CurrentSettings;
        if (!HasUserDefault)
            CanRevertToDefault = _session.CanEditSettings; // factory path always available when editable
        else
            CanRevertToDefault = _session.CanEditSettings && !UserDefaultSettings.Matches(live, _presetStore);
        RevertToDefaultCommand.NotifyCanExecuteChanged();

        CanRevertToSaved = _session.CanEditSettings && (_session.HasUnsavedChanges || HasPendingInput);
        RevertToSavedTip = CanRevertToSaved
            ? Localizer.Te("save.revert_tip",
                "Replace live settings with the driver’s saved file, discarding unsaved changes.")
            : Localizer.Te("save.revert_tip_disabled",
                "Nothing to revert — live settings already match the driver’s saved file.");
        if (!HasUserDefault)
            RevertToDefaultTip = Localizer.Te("save.default.revert_tip_no_user",
                "You have not saved your own default yet. This restores the factory settings.");
        else if (!CanRevertToDefault)
            RevertToDefaultTip = Localizer.Te("save.default.revert_tip_matches",
                "Already matching your saved default.");
        else
            RevertToDefaultTip = Localizer.Te("save.default.revert_tip",
                "Restore your saved default. If you have not saved one, restores the factory settings.");
    }

    private async Task<bool> ConfirmRevertAsync()
    {
        if (_session.SettingsBusy || _prompting) return false;
        _prompting = true;
        try
        {
            if (!await _dialogs.ShowConfirmAsync("Revert to saved settings?",
                "This replaces the driver's live settings with its saved file and discards unsaved edits. Nothing is saved."))
                return false;
            ResetEditorInput();
            return true;
        }
        finally { _prompting = false; }
    }

    [RelayCommand]
    private async Task ReloadSettings()
    {
        if (_session.SettingsBusy) return;
        if ((HasPendingInput || _session.SettingsPaused) && !await _dialogs.ShowConfirmAsync(
            "Reload current Driver settings?",
            // "your applied changes survive this" was a promise this cannot keep: another editor, the
            // daemon's own recovery, or a write nobody waited for may have replaced them already. Reload
            // shows what is there; it cannot vouch for how it got there.
            "Pending local edits will be discarded. Reload reads the driver's current live "
            + "settings. It does not restore the saved file or save anything. Applied changes are "
            + "retained only if they are still present in the driver."))
            return;
        _session.SettingsBusy = true;
        try
        {
            ResetEditorInput();
            await _session.ReloadSettingsAsync();
            if (!_session.SettingsPaused && _session.SaveState != SettingsSaveState.CouldNotCheck)
                ActionConfirmation.Show("confirm.settings_reloaded", "Settings reloaded");
        }
        finally { _session.SettingsBusy = false; }
    }

    private bool _prompting;
    private bool _touchAutoApplying;

    /// <summary>PR #38 item 6: when a connected PTH-651's profile has no touch trackpad filter yet, add it and
    /// apply once, so touch works without the user changing another setting first. Saved too, unless the
    /// user already had unsaved edits (then it is applied now and saved with their next save). Only for the
    /// app's own daemon. Runs on each load but does nothing once the filter is there.</summary>
    private async Task AutoApplyTouchTrackpadAsync()
    {
        if (_touchAutoApplying || !_session.IsAppOwnedDaemon || _session.SettingsBusy) return;
        var connected = _session.DetectedTablets.Select(t => t.Name).ToList();
        if (_session.CurrentSettings is not { } settings || !Domain.TouchTrackpad.NeedsAutoAdd(settings, connected)) return;
        _touchAutoApplying = true;
        try
        {
            bool hadUnsaved = _session.HasUnsavedChanges;
            if (PerAppBindingRuntime.Shared?.OverlayLive == true) await PerAppBindingRuntime.Shared.EnsureAllOnDaemonAsync();
            if (_session.CurrentSettings is not { } fresh || !Domain.TouchTrackpad.AutoAdd(fresh, connected)) return;
            await _session.ApplySettingsAsync(fresh);
            // V28 (third review): not while changes kept from the last quit wait to be restored — a save would delete
            // that snapshot. The added filter is then saved with the user's next save (or by auto-save).
            if (!hadUnsaved && !UnsavedSnapshot.Exists(_session.SnapshotDirectory)) await _session.SaveSettingsAsync();
            AppLog.Info("Touch trackpad set up for a connected touch tablet (PTH-651, or Bamboo Pen & Touch where it starts off).");
        }
        finally { _touchAutoApplying = false; }
    }

    /// <summary>Version 16 BETA 3: before going back to Version 15 or earlier, put every ring-mode table in the
    /// layout that version reads (see <see cref="RingDowngrade"/>) and save it.</summary>
    private async Task PrepareRingsForOlderVersionAsync()
    {
        if (PerAppBindingRuntime.Shared?.OverlayLive == true) await PerAppBindingRuntime.Shared.EnsureAllOnDaemonAsync();
        if (_session.CurrentSettings is not { } settings) return;
        if (!RingDowngrade.Convert(settings)) return;
        await _session.ApplySettingsAsync(settings);
        await _session.SaveSettingsAsync();
    }

    public async Task<bool> ResolveUnsavedSettingsAsync()
    {
        if (_prompting || _session.SettingsBusy) return false;
        if (!_session.HasUnsavedChanges && !HasPendingInput) return true;
        Helpers.UnsavedSettingsChoice choice;
        _prompting = true;
        try { choice = await Helpers.Dialogs.ShowUnsavedSettingsAsync(); }
        finally { _prompting = false; }
        if (choice == Helpers.UnsavedSettingsChoice.Cancel) return false;
        if (choice == Helpers.UnsavedSettingsChoice.Save) return await SaveNowAsync();
        Services.UnsavedSnapshot.Delete(_session.SnapshotDirectory);   // R11: discarded
        ResetEditorInput();
        return true;
    }

    /// <summary>Item 15 (#26): before an import writes the driver settings, the user saves or throws away their
    /// unsaved edits. A throw-away also reloads the driver's settings, so no unsaved edits are left for the
    /// restart to offer to save over the import. False = cancelled (or edits still pending): don't import.</summary>
    private async Task<bool> ResolveUnsavedBeforeImportAsync()
    {
        if (!await ResolveUnsavedSettingsAsync()) return false;
        if (_session.HasUnsavedChanges && _session.IsConnected) await _session.ReloadSettingsAsync();
        return !_session.HasUnsavedChanges;
    }

    /// <summary>Version 2: the quit prompt. Never blocks on the daemon and always lets the quit finish.</summary>
    public async Task<bool> ResolveUnsavedForQuitAsync()
    {
        if (_prompting) return false;
        if (!_session.HasUnsavedChanges && !HasPendingInput) return true;
        Helpers.UnsavedSettingsChoice choice;
        _prompting = true;
        try { choice = await Helpers.Dialogs.ShowUnsavedSettingsAsync(forQuit: true); }
        finally { _prompting = false; }
        return await Services.QuitSave.ResolveAsync(choice, _session.IsConnected && !_session.SettingsBusy,
            SaveNowAsync, () => _session.WriteUnsavedSnapshot(),
            () => { Services.UnsavedSnapshot.Delete(_session.SnapshotDirectory); ResetEditorInput(); },
            m => AppLog.Warn(m));
    }

    // Throttle so rapid focus flicker doesn't spam the daemon; the reload itself is coalesced anyway.
    private long _lastActivationReloadTick;

    /// <summary>The window regained focus — re-pull settings so an external edit made while we were in
    /// the background (e.g. the user changed the mapping in the OTD UX and alt-tabbed back) is reflected
    /// promptly instead of waiting for the ~30s fallback poll. The reload flows through the session's
    /// DataLoaded, which runs <see cref="ReconcileOpenTabletDetails"/>.</summary>
    public void OnWindowActivated()
    {
        // Item 7 (#15): coming back from System Settings, Home drops the Reset permissions card at once.
        Dashboard.RecheckAccessibility();
        if (!_session.IsConnected) return;
        var now = Environment.TickCount64;
        if (now - _lastActivationReloadTick < 750) return;
        _lastActivationReloadTick = now;
        _ = _session.ReloadAsync();
    }

    partial void OnCurrentPageChanged(ObservableObject? oldValue, ObservableObject? newValue)
    {
        // Item 7 (#15): Home re-reads the permissions each time it's shown.
        if (newValue is DashboardViewModel home) home.RecheckAccessibility();

        // Stop the debug stream when leaving the ADVANCED tabbed page (which hosts Diagnostics).
        // The tabbed-page view also stops it on tab-switch; this covers navigating away entirely.
        if (ReferenceEquals(oldValue, Advanced) && !ReferenceEquals(newValue, Advanced))
            _ = Diagnostics.StopDebuggingAsync();

        // Start/stop the Test page's driver-input source so the daemon debug stream is only on
        // while Test is visible (same lifecycle treatment as Diagnostics).
        if (ReferenceEquals(newValue, Test) && !ReferenceEquals(oldValue, Test))
            _ = Test.ActivateAsync();
        else if (ReferenceEquals(oldValue, Test) && !ReferenceEquals(newValue, Test))
            _ = Test.DeactivateAsync();

        // Rescan hotkeys when the settings page opens so newly saved presets are available.
        if (ReferenceEquals(newValue, Settings))
        {
            _ = Hotkeys.RefreshAsync();
        }

        // Refresh the page-menu highlight — every page highlights via its own IsSelected.
        foreach (var section in NavSections)
            section.IsSelected = ReferenceEquals(CurrentPage, section.Page);
        OnPropertyChanged(nameof(ContentScrollBarVisibility));
        OnPropertyChanged(nameof(ShowTabletSwitcher));
        OnPropertyChanged(nameof(ShowNavOptions));
        OnPropertyChanged(nameof(ShowHomeLinks));
        OnPropertyChanged(nameof(PageInputEnabled));
    }

    /// <summary>Whether the shell's top bar shows the tablet switcher (#switcher-in-shell): on the three
    /// pages that scope what they show to one tablet — TABLET, PEN and SCRIBBLE. PenPageViewModel derives
    /// from TabletPageViewModel, so the one type test covers the first two.
    /// <para>
    /// Scribble used to carry its OWN switcher instead, in the page's control row, and only when two or
    /// more tablets were connected — so the app taught two different answers to "is there a switcher, and
    /// where?" (#697). One rule now: it is in the top bar, on all three, always. The binding stays on
    /// TabletPage because every one of them writes through AppSession.SetActiveTablet, and Scribble
    /// follows ActiveTabletName like the others.
    /// </para></summary>
    public bool ShowTabletSwitcher => CurrentPage is TabletPageViewModel or TestViewModel;
    /// <summary>V36: Options… in the top row, only on the Tablet page.</summary>
    public bool ShowNavOptions => CurrentPage is TabletPageViewModel;
    /// <summary>Build R6: Home's six links sit in the nav row's right cluster, top-aligned with the tabs.
    /// Version 29: the Setting search box under the tabs shows on Home too.</summary>
    public bool ShowHomeLinks => CurrentPage is DashboardViewModel;

    /// <summary>Version 29: Home's "Setting search" box.</summary>
    public SettingSearchViewModel Search { get; } = new();

    /// <summary>Version 29: open the page and tab a setting-search route names (the window then opens the
    /// sub-tab and marks the words). False for a route this app doesn't know.</summary>
    public bool OpenSearchPage(Services.SettingSearchRoute route)
    {
        switch (route.Page)
        {
            case "home": Navigate(Dashboard); return true;
            case "scribble": Navigate(Test); return true;
            case "tablet": Navigate(TabletPage); return true;
            case "settings" when Enum.TryParse<SettingsTab>(route.Tab, out var s):
                OpenSettingsTab(s); return true;
            case "advanced" when Enum.TryParse<AdvancedTab>(route.Tab, out var a):
                OpenAdvancedTab(a); return true;
            default: return false;
        }
    }

    private bool _disposed;

    /// <summary>Idempotent (R12): the window close disposes the shell, and its owner may again; the second
    /// call threw ObjectDisposedException from the child view models' cancellation sources.</summary>
    public void Dispose()
    {
        _session.SettingsReplaced -= RefreshDefaultButtons;
        _session.PropertyChanged -= OnSessionPropertyChangedForDefaults;
        AutoSave.Changed -= OnAutoSaveSwitched;
        if (_disposed) return;
        _disposed = true;
        _autoSaveTimer.Stop();
        _session.DataLoaded -= RebuildTablets;
        _session.DataLoaded -= ReconcileOpenTabletDetails;
        _session.DataLoaded -= RefreshTabletNotices;
        _session.SettingsReplaced -= ResetEditorInput;
        _perAppBindings?.Dispose();
        if (ReferenceEquals(PerAppBindingRuntime.Shared, _perAppBindings))
            PerAppBindingRuntime.Shared = null;
        _penBusy?.Dispose();
        _autoMapper.Dispose();    // unsubscribes DataLoaded (first-detection auto-mapping)
        _winInkAutoSetup.Dispose(); // unsubscribes DataLoaded (Windows Ink auto-setup)
        Daemon.Dispose();         // stops the connection card's uptime timer + unsubscribes
        _daemonStatus.Dispose();  // unsubscribes from session PropertyChanged
        foreach (var vm in _tabletDetails.Values) vm.Dispose(); // unsubscribe per-tablet detection
        Diagnostics.Dispose();    // stops debugging + unsubscribes connection sync
        Dashboard.Dispose();      // cancels VMulti install/uninstall token + unsubscribes
        _statusLed.Dispose();
        _ringLeds.Dispose();
        _oledTimer.Stop();
        _oledLabels.Dispose();
        Presets.Dispose();        // unsubscribes DataLoaded
        Hotkeys.Dispose();        // unsubscribes DataLoaded
        Test.Dispose();           // stops the daemon debug stream if running
        Log.Dispose();        // unsubscribes the daemon log stream + connection sync
        Plugins.Dispose();        // unsubscribes DataLoaded
        WindowsInk.Dispose();     // unsubscribes DataLoaded + connection sync
        VMulti.Dispose();         // cancels the VMulti install/uninstall token
        DriverCleanup.Dispose();
        _conflicts.Dispose();
        _watchdog.Dispose();
        _health.Dispose();        // unsubscribes from DataLoaded + connection changes
        _profileHotkeys.Dispose(); // drops its registrations + event hook (shared service, not disposed here)
        _monitorHotkeys.Dispose(); // drops its registration + event hook
        _globalHotkeys.Dispose();  // destroys the shared message-only hotkey window

        // Last, after everything that unsubscribes from it. It used to sit above DriverCleanup, the
        // conflict monitor and the health service, all of which detach handlers from a session that had
        // already gone. Detaching from a disposed object is harmless in itself, which is why this
        // survived -- but the ordering said those three did not depend on the session, and they do.
        _session.Dispose();       // cancels the connect/poll loops, disposes the daemon client + load gate
    }
}

/// <summary>A flat leaf node in the page navigation bar (#477): a label, the page it opens, a selection
/// flag the page menu highlights (synced by the shell on navigation), and a visibility flag (feature-gated
/// entries hide themselves). Clicking it runs the shell's Navigate command with <see cref="Page"/>.</summary>
public partial class NavLeafViewModel : ObservableObject
{
    public NavLeafViewModel(string label, ObservableObject page, bool isVisible = true)
    {
        _label = label;
        Page = page;
        _isVisible = isVisible;
    }

    [ObservableProperty] private string _label;
    public ObservableObject Page { get; }
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isVisible;
}

public record ConfigurationItem(string Name, string FileName, string Path, string SizeText);

/// <summary>
/// View-model record for a settings snapshot file shown in the Saved Settings list.
/// Plain-property record so Avalonia bindings can resolve Name/LastModified directly
/// (JObject indexer bindings stopped rendering for TextBlock.Text in Avalonia 12).
/// </summary>
public record PresetInfo(string Name, string Path, string Content, string LastModified);
