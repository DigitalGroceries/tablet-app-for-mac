using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.ViewModels;

/// <summary>
/// View model for the About page. First step of the page-view-model split (#14 phase 2):
/// the About page owns no shared state, so it moves cleanly out of <see cref="MainViewModel"/>.
/// The view is re-pointed to this VM via a DataContext binding, so navigation is unchanged.
/// </summary>
public partial class AboutViewModel : ObservableObject
{
    private readonly IDialogService? _dialogs;
    private readonly Func<string?>? _detectedTabletName;

    /// <param name="dialogs">Used by the RESOURCES "Supported tablets" link to open the in-app catalog.
    /// Optional so the parameterless case (e.g. tests) keeps working.</param>
    /// <param name="detectedTabletName">Supplies the connected tablet to highlight in that dialog.</param>
    public AboutViewModel(IDialogService? dialogs = null, Func<string?>? detectedTabletName = null)
    {
        _dialogs = dialogs;
        _detectedTabletName = detectedTabletName;
        Services.Localizer.EnsureLoaded();
        Services.Localizer.LanguageChanged += () =>
        {
            OnPropertyChanged(nameof(GetHelpLabel));
            OnPropertyChanged(nameof(SupportedTabletsLabel));
            OnPropertyChanged(nameof(SourceCodeLabel));
            OnPropertyChanged(nameof(ReleasesLabel));
            OnPropertyChanged(nameof(FeedbackLabel));
            OnPropertyChanged(nameof(UserManualLabel));
            OnPropertyChanged(nameof(CreditsLabel));
            OnPropertyChanged(nameof(CreditsBlurb));
            OnPropertyChanged(nameof(RecommendLabel));
            OnPropertyChanged(nameof(RecommendText));
            OnPropertyChanged(nameof(CopyLabel));
            OnPropertyChanged(nameof(AboutBlurb));
            OnPropertyChanged(nameof(AppVersion));
            OnPropertyChanged(nameof(AppVersionSentence));
            OnPropertyChanged(nameof(AboutLineText));
            OnPropertyChanged(nameof(CheckUpdatesLabel));
            OnPropertyChanged(nameof(UpdateNowLabel));
            OnPropertyChanged(nameof(UpdateAutomaticallyLabel));
            OnPropertyChanged(nameof(UpdateNowLabel));
            OnPropertyChanged(nameof(TryBetaLabel));
            OnPropertyChanged(nameof(GoBackLabel));
            OnPropertyChanged(nameof(GoBackTip));
            OnPropertyChanged(nameof(EarlierLabel));
        };
        // Keep Home's update UI in sync with the pen-menu tray (shared AppUpdateState).
        Services.AppUpdateState.Shared.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is null or nameof(Services.AppUpdateState.Status))
                UpdateStatus = Services.AppUpdateState.Shared.Status;
            if (e.PropertyName is null or nameof(Services.AppUpdateState.UpdateReady)
                or nameof(Services.AppUpdateState.HasStableOffer) or nameof(Services.AppUpdateState.HasBetaOffer)
                or nameof(Services.AppUpdateState.HasGoBackOffer))
                SyncUpdateOffers();
        };
        UpdateStatus = Services.AppUpdateState.Shared.Status;
        SyncUpdateOffers();
    }

    public string GetHelpLabel => Services.Localizer.T("home.get_help");
    public string SupportedTabletsLabel => Services.Localizer.T("home.supported_tablets");
    public string SourceCodeLabel => Services.Localizer.T("home.source_code");
    public string ReleasesLabel => Services.Localizer.T("home.releases");
    public string FeedbackLabel => Services.Localizer.T("home.feedback");
    public string UserManualLabel => Services.Localizer.T("home.user_manual");
    public string CreditsLabel => Services.Localizer.T("home.credits");
    public string CreditsBlurb => Services.Localizer.T("home.licence_blurb");
    public string AboutBlurb => Services.Localizer.T("home.about_blurb");
    /// <summary>V32 (Digital Groceries, 1 Dec 2026: "Make the app version to be written in a new line."): the version sits on its own line under the sentence.</summary>
    public string AboutLineText => AboutBlurb.TrimEnd() + "\n" + AppVersionSentence;
    public string CheckUpdatesLabel => Services.Localizer.T("update.check_now");
    public string UpdateNowLabel => Services.AppUpdateState.Shared.StableOffer is { } s
        ? Services.Localizer.Tf("update.install_stable", ("version", s.Label)) : Services.Localizer.T("update.now");
    /// <summary>Version 14: "Try Version 15 BETA 1".</summary>
    public string TryBetaLabel => Services.AppUpdateState.Shared.BetaOffer is { } b
        ? Services.Localizer.Tf("update.try_beta", ("beta", b.Label)) : "";
    /// <summary>Version 24: short Home label "Previous Version"; the full "Go back to Version N" is the tooltip.</summary>
    public string GoBackLabel => Services.AppUpdateState.Shared.GoBackOffer is { }
        ? Services.Localizer.Te("update.go_back_short", "Previous Version") : "";
    /// <summary>Version 14 wording, kept as the tooltip: "Go back to Version 13".</summary>
    public string GoBackTip => Services.AppUpdateState.Shared.GoBackOffer is { } g
        ? Services.Localizer.Te("update.go_back", "Go back to Version {version}").Replace("{version}", g.Label) : "";
    /// <summary>Version 15: "Earlier versions…" (always shown, stable or BETA).</summary>
    public string EarlierLabel => Services.Localizer.T("update.earlier");
    public string UpdateAutomaticallyLabel => Services.Localizer.T("update.automatic");

    // R18: targets live in Services.AppLinks (TODO placeholders until the user's pages exist).
    public string? RepoUrl => AppLinks.SourceCode;
    public string? ReleasesUrl => AppLinks.Releases;
    public string? CreditsUrl => AppLinks.CreditsAndLicences;
    public string? HelpUrl => AppLinks.GetHelp;
    public bool HasRepoUrl => RepoUrl != null;
    public bool HasReleasesUrl => ReleasesUrl != null;
    public string? FeedbackUrl => AppLinks.Feedback;
    /// <summary>Version 31 (Digital Groceries, 30 Nov 2026, after a user asked by email where to give): Home's Donation
    /// button opens the website's Support page.</summary>
    public string? SupportUrl => AppLinks.Support;
    public string DonationLabel => Services.Localizer.Te("home.donation", "Donation");
    /// <summary>Version 31 test build 3 (Digital Groceries, 1 Dec 2026): "Tell a friend", right of "Credits and
    /// licences", opens a small frame with a ready text and the download address to copy and send.</summary>
    public string RecommendLabel => Services.Localizer.Te("home.recommend", "Tell a friend");
    public string RecommendText => Services.Localizer.Te("home.recommend.text", "You can download it here: {url}").Replace("{url}", AppLinks.Download);
    public string CopyLabel => Services.Localizer.Te("scribble.copy", "Copy");
    public bool HasFeedbackUrl => FeedbackUrl != null;
    public bool HasCreditsUrl => CreditsUrl != null;
    public string HelpTip => "Report a bug, ask a question or send feedback";

    /// <summary>Raised when User manual should open the in-app manual.</summary>
    public event System.Action? ManualRequested;

    /// <summary>Version 22 BETA 3 (owner's request): Feedback opens the in-app report (problem or recommendation, with
    /// pictures) instead of the website.</summary>
    public event System.Action? ReportRequested;
    public string ReportTip => ReportViewModel.MenuLabel.TrimEnd('…');

    [RelayCommand]
    private void OpenReport() => ReportRequested?.Invoke();

    [RelayCommand]
    private void OpenHelp() => ManualRequested?.Invoke();   // Version 19 BETA 2: always the offline manual, in the main window

    /// <summary>Bare version token from the assembly (release workflow stamps the tag at build).</summary>
    static readonly string? InfoVersion = Assembly.GetExecutingAssembly()
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
    readonly string _versionNumber = AppVersionInfo.Number(InfoVersion);

    /// <summary>Localised "Version N" for Home's About line; a test build says "Version 26 test" (Digital Groceries, 12 Nov 2026).</summary>
    public string AppVersion => Services.Localizer.Tf("home.version", ("version", _versionNumber));

    /// <summary>"Version N." — a closing sentence for the About paragraph rather than a line or
    /// a heading suffix of its own. The version is reference matter: worth having to hand when reporting a
    /// problem, not worth its own row in the column.</summary>
    public string AppVersionSentence => AppVersion + ".";

    // Version 7: updates (state shared with the pen-menu tray via AppUpdateState).
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private string _updateStatus = "";
    /// <summary>A newer stable version (Home's "Install Version N" button).</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private bool _updateReady;
    /// <summary>Version 14: a newer BETA to try.</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private bool _betaOfferReady;
    /// <summary>Version 14: running a BETA; the stable version to go back to.</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private bool _goBackReady;

    void SyncUpdateOffers()
    {
        var u = Services.AppUpdateState.Shared;
        UpdateReady = u.HasStableOffer;
        BetaOfferReady = u.HasBetaOffer;
        GoBackReady = u.HasGoBackOffer;
        OnPropertyChanged(nameof(UpdateNowLabel));
        OnPropertyChanged(nameof(TryBetaLabel));
        OnPropertyChanged(nameof(GoBackLabel));
        OnPropertyChanged(nameof(GoBackTip));
    }
    public bool UpdateAutomatically { get => Services.Updater.Automatic; set => Services.Updater.Automatic = value; }

    [RelayCommand]
    private async Task CheckForUpdates()
    {
        if (await Services.AppUpdateState.Shared.CheckAsync())
            Services.ActionConfirmation.Show("confirm.update_checked", "Checked for updates");
    }

    [RelayCommand]
    private async Task UpdateNow()
    {
        if (Services.AppUpdateState.Shared.StableOffer is { } s) await Services.AppUpdateState.Shared.InstallAsync(s);
    }

    /// <summary>Version 14: install the BETA after saying it isn't tested yet.</summary>
    [RelayCommand]
    private async Task TryBeta()
    {
        if (Services.AppUpdateState.Shared.BetaOffer is not { } b) return;
        if (await Views.UpdatePromptWindow.AskBetaAsync(b.Label)) await Services.AppUpdateState.Shared.InstallAsync(b);
    }

    /// <summary>Version 14: from a BETA back to the stable version.</summary>
    [RelayCommand]
    private async Task GoBack()
    {
        if (Services.AppUpdateState.Shared.GoBackOffer is not { } g) return;
        if (await Views.UpdatePromptWindow.AskGoBackAsync(g.Label)) await Services.AppUpdateState.Shared.InstallAsync(g);
    }

    /// <summary>Version 15 (Digital Groceries, 27 Oct 2026: "All versions stable or beta should allow the users to downgrade to
    /// an earlier version"): checks GitHub if needed, then offers the earlier stable versions.</summary>
    [RelayCommand]
    private async Task ChooseEarlier()
    {
        var u = Services.AppUpdateState.Shared;
        if (u.IsBusy) return;
        if (u.EarlierOffers.Count == 0) await u.CheckAsync();
        if (u.EarlierOffers.Count == 0) { u.ReportNoEarlier(); return; }
        if (await Views.UpdatePromptWindow.ChooseEarlierAsync(u.EarlierOffers) is { } r) await u.InstallAsync(r);
    }

    /// <summary>Called on every launch (Version 26, Digital Groceries 10 Nov 2026: "check at every start of the app and not
    /// just once a week"). With "Update automatically" on, downloads then asks
    /// OK to install; otherwise asks before downloading. Version 14: only a newer stable version is offered
    /// this way (a BETA only to someone already running a BETA); other BETAs are a choice on Home.</summary>
    /// <remarks>V29 (Digital Groceries, 20 Nov 2026: "The app shows a message on the Mac screen after every Mac boot saying that it checked for
    /// updates. Remove that. The login should be silent like all other Mac apps."): the launch check never shows "Checked for
    /// updates" (that line answers a click on Check for updates now), and at a login start (the app starts hidden) it opens no
    /// window either: a found update waits on Home ("Install Version N") until the user opens the app.</remarks>
    public Task LaunchCheckAsync() => LaunchCheckAsync(Program.LaunchInBackground);

    /// <summary>What the launch check does once it knows whether an update is waiting. Never a window at a login start.</summary>
    public enum LaunchUpdateStep { Nothing, Ask, DownloadThenAsk }

    internal static LaunchUpdateStep LaunchStep(bool updateWaiting, bool automatic, bool loginStart) =>
        !updateWaiting || loginStart ? LaunchUpdateStep.Nothing
        : automatic ? LaunchUpdateStep.DownloadThenAsk : LaunchUpdateStep.Ask;

    internal async Task LaunchCheckAsync(bool loginStart)
    {
        await Services.AppUpdateState.Shared.CheckAsync();       // quietly: no "Checked for updates" on screen
        var pending = Services.AppUpdateState.Shared.Pending;
        var step = LaunchStep(pending != null, UpdateAutomatically, loginStart);
        if (pending != null && step == LaunchUpdateStep.Nothing)
            Services.AppLog.Info($"Update check at login: Version {pending.Label} is available; it waits on Home (no window at login).");
        if (pending == null || step == LaunchUpdateStep.Nothing) return;
        if (step == LaunchUpdateStep.DownloadThenAsk)
        {
            var err = await Services.AppUpdateState.Shared.DownloadPendingAsync();
            if (err != null) return;
            if (await Views.UpdatePromptWindow.AskReadyAsync(pending.Label))
                await Services.AppUpdateState.Shared.ApplyPendingAsync();
            return;
        }
        if (await Views.UpdatePromptWindow.AskAsync(pending.Label)) await Services.AppUpdateState.Shared.InstallAsync(pending);
    }

    /// <summary>Opens a URL in the user's default browser.</summary>
    /// <remarks>
    /// The four links this serves are constants on this class, so the helper's https-only rule changes
    /// nothing here today (#889). It is the default being the safe one rather than each caller being
    /// trusted to stay that way.
    /// </remarks>
    [RelayCommand]
    private void OpenUrl(string? url) { if (url != null) Services.PlatformShell.OpenUrl(url); }

    /// <summary>Show OTD's built-in supported-tablets catalog in an in-app dialog (#155), highlighting the
    /// connected tablet. The RESOURCES-card entry point — replaces the former standalone Home card.</summary>
    [RelayCommand]
    private async Task OpenSupportedTablets()
    {
        if (_dialogs == null) return;
        await _dialogs.ShowSupportedTabletsAsync(_detectedTabletName?.Invoke());
    }
}
