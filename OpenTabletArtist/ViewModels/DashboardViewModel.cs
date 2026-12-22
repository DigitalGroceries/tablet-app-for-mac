using System;
using System.Threading.Tasks;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Domain.Health;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.ViewModels;

/// <summary>
/// View model for the Dashboard — the application's home/status page. Surfaces the health checklist
/// ("Needs attention"), the tablets overview, and the startup toggle. The daemon appears here only when
/// there's a problem, via the shared <see cref="DaemonStatusViewModel"/>; the full daemon status +
/// controls live on the Daemon page (Advanced → OpenTabletDriver).
/// </summary>
public partial class DashboardViewModel : ObservableObject, IDisposable
{
    private readonly AppSession _session;
    private readonly IDialogService _dialogs;
    // Navigate the shell to a tablet's in-app settings page for a health-issue "Fix", optionally
    // deep-linking to the tab that carries the fix.
    private readonly Action<string, TabletDetailTab?> _navigateToTablet;
    private readonly Action? _openDriverCleanup;
    private readonly Action? _openWindowsInk;
    private readonly Action? _openVMulti;
    private readonly Action? _openConfigs;

    public DashboardViewModel(AppSession session, DaemonStatusViewModel daemon, IDialogService dialogs,
        Action<string, TabletDetailTab?> navigateToTablet, HealthService health, TabletsOverviewViewModel tablets,
        Action? openDriverCleanup = null, Action? openWindowsInk = null, Action? openVMulti = null,
        Action? openConfigs = null)
    {
        _session = session;
        Avalonia.Threading.Dispatcher.UIThread.Post(UpdatePermissionPoll);
        Daemon = daemon;
        _dialogs = dialogs;
        _navigateToTablet = navigateToTablet;
        _openDriverCleanup = openDriverCleanup;
        _openWindowsInk = openWindowsInk;
        _openVMulti = openVMulti;
        _openConfigs = openConfigs;
        Health = health;
        TabletsOverview = tablets;
        // The RESOURCES "Supported tablets" link opens the same in-app catalog the old Home card did,
        // highlighting whichever tablet is currently detected (#155).
        About = new AboutViewModel(dialogs,
            () => TabletsOverview.Tablets.FirstOrDefault(t => t.IsDetected)?.Name);
        About.ManualRequested += () => Avalonia.Threading.Dispatcher.UIThread.Post(Views.ManualWindow.ShowManual);
        About.ReportRequested += () => Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = Views.ReportWindow.OpenAsync("Home"));
        // Version 26: update check at every launch (was weekly from Version 7; auto: download then OK to install).
        // V36 item 44d (22 Dec 2026): never in a test run. Every test that built a main window ran a real update check; when another
        // test had just marked a newer release as known, it put "Update available" into that window, and the next sheet tests failed.
        if (System.OperatingSystem.IsMacOS() && !Services.ScreenMasks.IsTestRun())
            Avalonia.Threading.Dispatcher.UIThread.Post(async () => await About.LaunchCheckAsync());

        _session.PropertyChanged += OnSessionPropertyChanged;

        // The all-clear line answers for this whole column, so it has to watch everything the column can
        // show — the health catalog AND the daemon card, which is deliberately not a health issue.
        Health.PropertyChanged += OnAttentionSourceChanged;
        Daemon.PropertyChanged += OnAttentionSourceChanged;
    }

    /// <summary>Shared daemon status/control surface. The Home problem card binds to it and shows only
    /// when <see cref="DaemonStatusViewModel.ShowDaemonProblem"/>; the full card lives on the Daemon page.</summary>
    public DaemonStatusViewModel Daemon { get; }

    /// <summary>The health-check catalog (#317); the Home "Needs attention" list binds to
    /// <c>Health.Issues</c>, and <see cref="RemediateCommand"/> dispatches each card's Fix button.</summary>
    public HealthService Health { get; }

    /// <summary>The tablets overview (list + supported-tablets link), merged into Home.</summary>
    public TabletsOverviewViewModel TabletsOverview { get; }

    /// <summary>The About content (what-is / help / resources / version), shown in Home's right column —
    /// the standalone About page was folded into Home. Home owns its own instance (constructed with the
    /// dialog service so its RESOURCES "Supported tablets" link can open the in-app catalog).</summary>
    public AboutViewModel About { get; }

    /// <summary>Perform an issue's primary fix: run the relevant command in place or navigate to where the
    /// setting lives.</summary>
    [RelayCommand]
    private void Remediate(HealthIssue? issue)
    {
        if (issue?.Remediation is { } r) Dispatch(r, issue);
    }

    /// <summary>Perform an issue's secondary action (#629) — the extra button beside Fix, e.g. an
    /// off-screen mapping's "Review", which opens the Display Mapping tab while Fix does the re-map.</summary>
    [RelayCommand]
    private void RemediateSecondary(HealthIssue? issue)
    {
        if (issue?.Secondary is { } r) Dispatch(r, issue);
    }

    /// <summary>The in-place "Fix" buttons: the overlay says it was done, only when the change reached the driver.</summary>
    private static async System.Threading.Tasks.Task ConfirmFixAsync(System.Threading.Tasks.Task<bool> fix)
    {
        if (await fix) Services.ActionConfirmation.Show("confirm.fixed", "Fixed");
    }

    private void Dispatch(Remediation r, HealthIssue issue)
    {
        switch (r.Area)
        {
            case RemediationArea.WindowsInk:
                _openWindowsInk?.Invoke();
                break;
            case RemediationArea.VMulti:
                _openVMulti?.Invoke();
                break;
            case RemediationArea.DriverCleanup:
                _openDriverCleanup?.Invoke();
                break;
            case RemediationArea.InputMonitoring:
                // A deep link into System Settings. There is no API to grant this on the user's behalf —
                // the most an app may do is open the pane where they can.
                OpenInputMonitoringSettings();
                break;
            case RemediationArea.Daemon:
                // Show the connection, don't act on it. This card reports which OpenTabletDriver is in
                // use, and adopting the user's own install is supported — restarting it (the old
                // behaviour) both undid their choice and put a confirmation dialog in front of a button
                // labelled "Review". See docs/design/official-otd-release.md.
                Daemon.OpenDaemonPageCommand.Execute(null);
                break;
            case RemediationArea.TabletPenBehavior:
                // Deep-link to Tablet › Pen, whose Movement panel carries the fix (R14).
                if (!string.IsNullOrEmpty(r.TabletName))
                    _navigateToTablet(r.TabletName, TabletDetailTab.PenBehavior);
                break;
            case RemediationArea.TabletDisplayMapping:
                // Deep-link to the tablet's page, on the Display Mapping tab that carries the fix.
                if (!string.IsNullOrEmpty(r.TabletName)) _navigateToTablet(r.TabletName, TabletDetailTab.DisplayMapping);
                break;
            case RemediationArea.TabletMapToPrimary:
                // Re-map the tablet's active area cleanly to the primary display in place, and persist.
                if (!string.IsNullOrEmpty(r.TabletName)) _ = ConfirmFixAsync(_session.MapTabletToPrimaryDisplayAsync(r.TabletName));
                break;
            case RemediationArea.TabletFixOffScreen:
                // V29 #126/#129: a whole-desktop mapping from an older monitor arrangement becomes All displays again.
                if (!string.IsNullOrEmpty(r.TabletName)) _ = ConfirmFixAsync(_session.FixOffScreenMappingAsync(r.TabletName));
                break;
            case RemediationArea.TabletResetRotation:
                // Snap the tablet's non-cardinal active-area rotation to the nearest standard angle, and persist.
                if (!string.IsNullOrEmpty(r.TabletName)) _ = ConfirmFixAsync(_session.ResetTabletRotationToCardinalAsync(r.TabletName));
                break;
            case RemediationArea.TabletPenDynamics:
                // Re-enable the always-on Pen Dynamics filter across profiles and persist.
                _ = ConfirmFixAsync(_session.EnsureDynamicsAsync());
                break;
            case RemediationArea.RestorePenBehavior:
                // Artist-pen-behavior bundle: re-enable Windows Ink + tip + pressure + tilt in one apply.
                _ = ConfirmFixAsync(_session.RestoreRecommendedPenBehaviorAsync(r.TabletName));
                break;
            case RemediationArea.Configs:
                // Open the CONFIGS page so the user can review/remove the override.
                _openConfigs?.Invoke();
                break;
            case RemediationArea.AcknowledgeLegacyDaemonPath:
                // Records that the explanation was read, and nothing else: no daemon is selected and none
                // is started, which is why the button says "Got it" rather than naming a copy. The old
                // location stays in settings.json untouched, so a downgrade still finds it.
                Services.AppSettings.Set(Services.HealthService.LegacyPathNoticeAcknowledgedKey, "true");
                Health.Refresh();
                break;
            case RemediationArea.DeveloperInducedWarning:
                // Synthetic warning from the Developer tab — "fixing" it just clears the induced flag.
                Services.DeveloperSettings.Instance.ClearInduced(issue.Severity);
                break;
        }
    }

    /// <summary>Privacy &amp; Security › Input Monitoring. macOS-only; a no-op elsewhere.</summary>
    [RelayCommand]
    private static void OpenInputMonitoringSettings()
        => Services.PlatformShell.OpenInputMonitoringSettings();

    /// <summary>Follow one of a multi-part issue's review links (#artist-pen-health) — each offending
    /// setting lives on a different Pen-page pivot, so navigate to the one that owns it.</summary>
    /// <remarks>
    /// The attribute is not decoration. Without it no <c>FollowLinkCommand</c> is generated, and
    /// <c>DashboardView.axaml</c> binds one — which is how every link on a health card became a button
    /// that did nothing, silently, for twelve days (#889).
    /// </remarks>
    [RelayCommand]
    private void FollowLink(HealthLink? link)
    {
        if (link is null) return;

        // Not every multi-part card is about a tablet: the OpenTabletDriver card's rows all lead to the
        // Daemon page, and routing those through the tablet deep-link would open a tablet named "".
        if (link.Area == RemediationArea.Daemon) { Daemon.OpenDaemonPageCommand.Execute(null); return; }

        var tab = link.Area switch
        {
            RemediationArea.TabletPenInputs => TabletDetailTab.PenInputs,
            _ => TabletDetailTab.PenBehavior, // TabletPenBehavior → Movement
        };
        // Every pen setting lives on Tablet › Pen (R14: the PEN page is gone).
        if (link.Area == RemediationArea.TabletPenTilt) tab = TabletDetailTab.PenTilt;
        _navigateToTablet(link.TabletName, tab);
    }

    /// <summary>Hidden developer affordance: right-clicking a synthetic ("developer-induced") card on Home
    /// clears whichever Developer-tab flag produced it. Ignored for real warnings, so they can't be
    /// dismissed this way.</summary>
    [RelayCommand]
    private void DismissDeveloperIssue(HealthIssue? issue)
    {
        if (issue is { IsDeveloperInduced: true })
            Services.DeveloperSettings.Instance.Dismiss(issue);
    }

    public bool HasTablet => _session.HasTablet;

    [ObservableProperty] private string _tabletStatusText = "No tablet detected";

    /// <summary>Version 7: macOS has not given the Accessibility grant, so the pen can't move the pointer.</summary>
    [ObservableProperty] private bool _accessibilityMissing = !Services.MacAccessibility.IsTrusted();
    public string AccessibilityMissingText => Services.MacAccessibility.MissingText;

    [RelayCommand]
    private void OpenAccessibility()
    {
        Services.PlatformShell.OpenAccessibilitySettings();
    }

    /// <summary>Re-checks both grants. Item 7 (#15): nothing used to call this, so Home kept the Reset
    /// permissions card from start-up even after setup was done. Now called when Home is shown, when the
    /// window becomes active, and every few seconds while a permission is still missing.</summary>
    public void RecheckAccessibility()
    {
        var (accessibilityMissing, permissionsMissing) = EvaluatePermissions(
            Services.MacAccessibility.IsTrusted(), Services.MacAccessibility.CanReadPen());
        AccessibilityMissing = accessibilityMissing;
        PermissionsMissing = permissionsMissing;
    }

    /// <summary>Pure: which Home cards a pair of grants calls for.</summary>
    public static (bool AccessibilityMissing, bool PermissionsMissing) EvaluatePermissions(bool trusted, bool canReadPen)
        => (!trusted, !trusted || !canReadPen);

    /// <summary>Pure: the permissions card shows while a grant is missing, or always when running from the
    /// disk image (by design: permissions won't stick there).</summary>
    public static bool PermissionsCardVisible(bool permissionsMissing, bool runningFromDiskImage)
        => permissionsMissing || runningFromDiskImage;

    private Avalonia.Threading.DispatcherTimer? _permissionPoll;

    /// <summary>Polls the grants every 2 s while one is missing, so the card goes once setup is done;
    /// stops by itself when both are there.</summary>
    private void UpdatePermissionPoll()
    {
        if (!OperatingSystem.IsMacOS()) return;
        if (PermissionsMissing)
        {
            if (_permissionPoll == null)
            {
                _permissionPoll = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                _permissionPoll.Tick += (_, _) => RecheckAccessibility();
            }
            _permissionPoll.Start();
        }
        else _permissionPoll?.Stop();
    }

    /// <summary>Issue #14: either permission is missing, so Home offers "Reset permissions".</summary>
    [ObservableProperty] private bool _permissionsMissing =
        !Services.MacAccessibility.IsTrusted() || !Services.MacAccessibility.CanReadPen();

    /// <summary>Running from the disk image or a translocated copy: permissions will not stick.</summary>
    public bool RunningFromDiskImage { get; } = Services.PermissionReset.IsRunningFromDiskImageOrTranslocated();
    public bool ShowPermissionsCard => PermissionsCardVisible(PermissionsMissing, RunningFromDiskImage);
    partial void OnPermissionsMissingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowPermissionsCard));
        if (!value) PermissionsResetStatus = "";
        UpdatePermissionPoll();
    }

    public string PermissionsResetBody => Services.Localizer.Te("home.perm_reset.body",
        "If the permission switches turn themselves off, macOS is still holding the entries for an older version. Reset them, then add this version again.");
    public string PermissionsResetButton => Services.Localizer.Te("home.perm_reset.button", "Reset permissions");
    public string RunningFromDiskImageText => Services.Localizer.Te("home.perm_reset.dmg",
        "Tablet App for Mac is running from the disk image or Downloads. Drag it into Applications and open it from there, or permissions will not stay on.");

    [ObservableProperty] private string _permissionsResetStatus = "";

    /// <summary>Item 5 / #15: async, so Home doesn't freeze while tccutil runs; the button is disabled
    /// until it finishes (AsyncRelayCommand doesn't run twice at once).</summary>
    [RelayCommand]
    private async Task ResetPermissions()
    {
        var ok = await Services.PermissionReset.RunAsync();
        PermissionsResetStatus = ok
            ? Services.Localizer.Tf("home.perm_reset.done", ("pane", Services.MacAccessibility.PointerPaneName()))
            : Services.Localizer.Te("home.perm_reset.failed", "The reset did not work. Remove the old entries by hand with −, then add this version with +.");
        Services.PlatformShell.OpenInputMonitoringSettings();
        RecheckAccessibility();
        if (ok) Services.ActionConfirmation.Show("confirm.permissions_reset", "Permissions reset");
    }

    /// <summary>True when this column really has nothing to say. The daemon problem card lives outside the
    /// health catalog by design (#317), so "no health issues" was never the same as "nothing is wrong" —
    /// and with no driver at all, Home said "Nothing needs attention" directly above a warning card
    /// explaining that nothing was connected.</summary>
    public bool ShowAllClear => !Health.HasIssues && !Daemon.ShowDaemonProblem;

    private void OnAttentionSourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HealthService.HasIssues)
            or nameof(DaemonStatusViewModel.ShowDaemonProblem))
            OnPropertyChanged(nameof(ShowAllClear));
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IDeviceData.HasTablet) or nameof(IDeviceData.TabletName))
        {
            OnPropertyChanged(nameof(HasTablet));
            TabletStatusText = _session.HasTablet ? $"{_session.TabletName} detected" : "No tablet detected";
        }
        if (e.PropertyName is nameof(AppSession.PendingOfflineOffer))
        {
            OnPropertyChanged(nameof(HasOfflineOffer));
            OnPropertyChanged(nameof(OfflineOfferText));
        }
    }

    // ------------------------------------------------------------------ TASKS #76

    /// <summary>"Choose your tablet" in the no-tablet state (set by the shell).</summary>
    public System.Windows.Input.ICommand? ChooseTabletCommand { get; set; }

    /// <summary>A different model is connected than the one set up beforehand: offer to copy the shared settings.</summary>
    public bool HasOfflineOffer => _session.PendingOfflineOffer != null;

    public string OfflineOfferText => _session.PendingOfflineOffer is { } o
        ? Localizer.Te("offer.text", OfflineOfferEnglish)
            .Replace("{connected}", o.Connected, StringComparison.Ordinal)
            .Replace("{chosen}", o.Chosen, StringComparison.Ordinal)
        : "";

    internal const string OfflineOfferEnglish =
        "Your {connected} is connected, but it isn't set up yet. You set up the {chosen} before. "
        + "Copy its pen and screen mapping settings to the {connected}?";

    [RelayCommand]
    private async System.Threading.Tasks.Task CopyOfflineSetup()
    {
        if (await _session.AnswerOfflineOfferAsync(copy: true))
            ActionConfirmation.Show("confirm.settings_copied", "Settings copied");
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task DismissOfflineOffer() => await _session.AnswerOfflineOfferAsync(copy: false);

    public void Dispose()
    {
        _permissionPoll?.Stop();
        _session.PropertyChanged -= OnSessionPropertyChanged;
        Health.PropertyChanged -= OnAttentionSourceChanged;
        Daemon.PropertyChanged -= OnAttentionSourceChanged;
    }
}
