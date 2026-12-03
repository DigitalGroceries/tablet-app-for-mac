using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace OpenTabletArtist.ViewModels;

/// <summary>
/// Landing page for the Tablets group (shown when its header is clicked / no tablet is selected).
/// Lists every known tablet — detected and remembered — with its detection status and last-seen time,
/// each navigable to its settings page. The row list and <see cref="HasTablets"/> are kept in sync by
/// the shell as tablets come and go (#307). (The supported-tablets catalog link now lives in Home's
/// About → RESOURCES card.)
/// </summary>
public partial class TabletsOverviewViewModel : ObservableObject
{
    [ObservableProperty] private bool _hasTablets;

    /// <summary>One row per known tablet, rebuilt by the shell on each data load.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSeveralTablets))] private List<TabletOverviewItemViewModel> _tablets = [];

    /// <summary>V33 #306 (Digital Groceries 3 Dec 2026: "Why would anyone knows that they need to double click in order to switch a tablet? If more
    /// than 1 tablets are added to the app the app needs to display that message under the Your tablets frame explaining the double click."):
    /// true with two or more tablets listed, which shows the double-click line under the frame.</summary>
    public bool HasSeveralTablets => Tablets.Count > 1;
}

/// <summary>One tablet on the overview: detection status + last-seen, navigable to its settings page.
/// Navigation is a callback supplied by the shell so the row stays UI-only (#307).</summary>
public partial class TabletOverviewItemViewModel : ObservableObject
{
    private readonly Action _navigate;
    private readonly Func<Task> _forget;

    public TabletOverviewItemViewModel(string name, bool isDetected, string statusText,
        string? statusDetail, Action navigate, Func<Task> forget, int keysNotSetUp = 0, Action? openExpressKeys = null,
        Func<Task>? addTablet = null, Action? choose = null)
    {
        _addTablet = addTablet;
        _choose = choose;
        Name = name;
        IsDetected = isDetected;
        StatusText = statusText;
        StatusDetail = statusDetail;
        _navigate = navigate;
        _forget = forget;
        KeysNotSetUp = keysNotSetUp;
        _openExpressKeys = openExpressKeys ?? navigate;
    }

    private readonly Action _openExpressKeys;

    /// <summary>V33 #309 (Digital Groceries 3 Dec 2026): this is the tablet the Tablet page shows, so Home shows its name in yellow.</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>V30 #200 B2 (Digital Groceries 23 Nov 2026; team vote: do this first): how many ExpressKeys do nothing yet (not counting
    /// keys the user turned Off). Home's card says so, with a link to the ExpressKeys page.</summary>
    public int KeysNotSetUp { get; }
    public bool HasKeysNotSetUp => KeysNotSetUp > 0;
    /// <summary>V30 build 3 (Digital Groceries 24 Nov, his words): "... not set up: Choose what they do or restore to factory settings".
    /// Build 4 (Digital Groceries 24 Nov, on build 3): "change the text to include "Click this button to choose what they do..."" - "I dont
    /// want to take any (IQ) chances".</summary>
    public string KeysNotSetUpText => KeysNotSetUp == 1
        ? Services.Localizer.Te("home.keys_not_set_up.one", "1 ExpressKey not set up: Click this button to choose what it does or restore to factory settings")
        : Services.Localizer.Te("home.keys_not_set_up.many", "{n} ExpressKeys not set up: Click this button to choose what they do or restore to factory settings").Replace("{n}", KeysNotSetUp.ToString());

    private readonly Func<Task>? _addTablet;

    /// <summary>V33 #279 (Digital Groceries, 2 Dec 2026): "Add a new tablet" sits between the card's CONNECTED line and its Forget button, so
    /// another model can be set up (from the supported list, MainViewModel.ChooseTablet) without unplugging or forgetting this one.
    /// Shown on the first card only.</summary>
    public bool ShowAddTablet => _addTablet != null;
    public string AddTabletText => Services.Localizer.Te("home.add_tablet", "Add a new tablet");

    [RelayCommand]
    private Task AddTablet() => _addTablet?.Invoke() ?? Task.CompletedTask;

    /// <summary>V30 build 3 (task list L6.2): the card's own red Forget button (was in the ••• menu).</summary>
    public string ForgetText => Services.Localizer.Te("home.forget", "Forget this tablet");

    [RelayCommand]
    private void OpenExpressKeys() => _openExpressKeys();

    public string Name { get; }
    public bool IsDetected { get; }
    public string StatusText { get; }
    /// <summary>The card's third line: CONNECTED, or when the tablet was last seen.</summary>
    public string? StatusDetail { get; }
    public bool HasStatusDetail => !string.IsNullOrEmpty(StatusDetail);

    /// <summary>#27 (Wacom comparison point 6, Mike Milo #30): a tablet that isn't found says where to look next,
    /// instead of only "Not detected".</summary>
    // V33: one click chooses the tablet, a double-click opens it (Digital Groceries' build 9 test), so the double-click wording is back.
    public string NotFoundHint => Services.Localizer.Te("home.not_found_hint", "Not found. Double-click to see what to try.");

    [RelayCommand]
    private void Open() => _navigate();

    // V33 build 9 test (Digital Groceries 3 Dec 2026: "When I click to change a tablet it changes it but it switches to the tablet pen page
    // which is not what I want."): one click chooses the tablet and Home stays (its name turns yellow, #309); a double-click opens its settings.
    private readonly Action? _choose;

    [RelayCommand]
    private void Choose() { if (_choose != null) _choose(); else _navigate(); }

    /// <summary>Forget this tablet — remove its saved profile from the settings.</summary>
    [RelayCommand]
    private Task Forget() => _forget();
}
