using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Reflection;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.ViewModels;

// Moved out of TabletDetailViewModel (#751). Nothing changed but the file it lives in: these
// are top-level types that never touched the editor's fields, so the move is mechanical and
// the editor is that much smaller to read.
//
// PenSwitchRowViewModel, one of the tablet editor's row/card types.

/// <summary>V35 #358: which press of a pen button a menu is for.</summary>
public enum PenPress { Main, Long, Double, Triple }

public partial class PenSwitchRowViewModel : ObservableObject
{
    private readonly PenSwitchKind _kind;
    private readonly int _penButtonIndex;
    private readonly Func<PenSwitchKind, int, PluginSettingStore?, Task> _applyAsync;
    private readonly Func<PenSwitchRowViewModel, Task>? _chooseAction;
    private PluginSettingStore? _store;

    public PenSwitchKind Kind => _kind;
    public int PenButtonIndex => _penButtonIndex;
    /// <summary>The binding this row currently shows (for the action editor's starting point).</summary>
    public PluginSettingStore? Store => _store;

    public PenSwitchRowViewModel(
        PenSwitchKind kind,
        int penButtonIndex,
        PluginSettingStore? store,
        bool canEdit,
        Func<PenSwitchKind, int, PluginSettingStore?, Task> applyAsync,
        Func<PenSwitchRowViewModel, Task>? chooseAction = null)
    {
        _kind = kind;
        _penButtonIndex = penButtonIndex;
        _applyAsync = applyAsync;
        _chooseAction = chooseAction;
        RefreshFromStore(store, canEdit);
        // V29 #198 (Digital Groceries 22 Nov, switching Bulgarian and English back and forth): the card's action text is worked out here,
        // so it is worked out again on a language change, not only after a restart.
        Localizer.LanguageChanged += () =>
        {
            OnPropertyChanged(nameof(SectionLabel));
            RefreshFromStore(_store, CanEdit);
            OnPropertyChanged(nameof(ModifiedLabel));
            foreach (var n in new[] { nameof(LongPressHeading), nameof(DoublePressHeading), nameof(TriplePressHeading),
                         nameof(LongPressButtonText), nameof(DoublePressButtonText), nameof(TriplePressButtonText),
                         nameof(SwitchOffText), nameof(SwitchOnText), nameof(LongPressLabel), nameof(DoublePressLabel), nameof(TriplePressLabel),
                         nameof(LongPressScreen), nameof(DoublePressScreen), nameof(TriplePressScreen) })
                OnPropertyChanged(n);
        };
    }

    public string SectionLabel => _kind switch
    {
        PenSwitchKind.Tip => Localizer.Te("tablet.pen.tip", "Pen tip"),
        PenSwitchKind.Eraser => Localizer.Te("tablet.eraser.heading", "Eraser"),
        PenSwitchKind.PenButton => ButtonLabel(_penButtonIndex),
        _ => "SWITCH"
    };

    static string ButtonLabel(int n)
    {
        var t = Localizer.T("tablet.pen.button_n");
        if (t == "tablet.pen.button_n") return $"Button {n}";
        return t.Replace("{number}", n.ToString(), StringComparison.Ordinal);
    }

    /// <summary>First row in the merged Pen Switches card — its separating divider is hidden.</summary>
    public bool IsFirst { get; set; }

    [ObservableProperty] private string _bindingLabel = "None";
    /// <summary>Plain-language name of the current binding for the simplified card's "Currently: …" line
    /// (e.g. "Mouse button", "Windows Ink (legacy)") — no plugin jargon (#pen-inputs-simplify).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModifiedLabel))]
    private string _currentPlainLabel = "None";

    /// <summary>V29 #182: "Modified to X" in the app's language (it was a fixed English StringFormat in the card, so a
    /// customised button read "Modified to B" in every language).</summary>
    public string ModifiedLabel => Localizer.Te("tablet.pen.modified_to", "Modified to {0}").Replace("{0}", CurrentPlainLabel ?? "", StringComparison.Ordinal);
    [ObservableProperty] private PenSwitchBindingMode _mode;
    [ObservableProperty] private bool _canEdit;

    /// <summary>On macOS a pen side switch can do any action (Absolute mode posts it directly; the Windows Ink
    /// limitation of #495 doesn't apply), so its card offers a Wacom-style "Change…" instead of a warning.
    /// Version 28 (#78, Daniel): the eraser end too, like Wacom's eraser (Erase or any other action).</summary>
    public bool CanChooseAction => _chooseAction != null && _kind is PenSwitchKind.PenButton or PenSwitchKind.Eraser
        && UiPlatform.IsMac;
    public bool ShowChooseAction => CanChooseAction && CanEdit;

    public bool IsRecommended => Mode == PenSwitchBindingMode.Auto && !CanChooseAction;
    public bool IsNotRecommended => Mode != PenSwitchBindingMode.Auto && !CanChooseAction;
    /// <summary>Show the "Use Adaptive" fix only when the switch isn't already on Adaptive and the host
    /// can apply changes.</summary>
    public bool ShowUseAdaptive => CanEdit && Mode != PenSwitchBindingMode.Auto;
    /// <summary>V35 #342c-3 (the owner, test build 3a2: "A whole button is missing"): a pen button's card always shows its
    /// Default button, in the same place on every card; while the button is already on its default it is greyed out
    /// (SetAutoCommand can't run) with the tip "Already on its default". The eraser keeps the old rule (shown only when changed).</summary>
    public bool ShowDefaultButton => _kind == PenSwitchKind.PenButton || ShowUseAdaptive;
    /// <summary>True while this input already does its default action (the Default button is greyed out).</summary>
    public bool IsOnDefault => Mode == PenSwitchBindingMode.Auto;

    partial void OnModeChanged(PenSwitchBindingMode value)
    {
        OnPropertyChanged(nameof(IsRecommended));
        OnPropertyChanged(nameof(IsNotRecommended));
        OnPropertyChanged(nameof(ShowUseAdaptive));
        OnPropertyChanged(nameof(ShowDefaultButton));
        OnPropertyChanged(nameof(IsOnDefault));
        SetAutoCommand.NotifyCanExecuteChanged();
    }

    partial void OnCanEditChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowChooseAction));
        OnPropertyChanged(nameof(ShowUseAdaptive));
        OnPropertyChanged(nameof(ShowDefaultButton));
        SetAutoCommand.NotifyCanExecuteChanged();
    }

    private void RefreshFromStore(PluginSettingStore? store, bool canEdit)
    {
        _store = store;
        CanEdit = canEdit;
        Mode = PenSwitchBinding.DetectMode(store, _kind, _penButtonIndex);
        BindingLabel = PenSwitchBinding.GetDisplayLabel(store, _kind, _penButtonIndex, GetPluginFriendlyName);
        CurrentPlainLabel = PenSwitchBinding.GetPlainCurrentLabel(store, _kind, _penButtonIndex, GetPluginFriendlyName);
        // A keystroke / mouse button / scroll reads as what it does ("Right click", "⌘Z"), not its type.
        if (RadialMenuBinding.IsPaletteOnly(store))   // V32 2 Dec 2026: a button that opens the colour palette alone
            CurrentPlainLabel = Localizer.Te("tablet.pen.palette_only_label", "Colour palette");
        else if (HoldKeyboardBinding.Is(store))   // V29 #160; V35 #342b: the hold is shown by the Long press switch, the box shows the click
            CurrentPlainLabel = AuxKeyBinding.Describe(new AuxBinding(AuxKind.Mouse, AuxCombo.Unbound, HoldKeyboardBinding.ReadButton(store), AuxKeyBinding.None));
        else if (AuxKeyBinding.ReadBinding(store) is { IsBound: true } action)
            CurrentPlainLabel = AuxKeyBinding.Describe(action);
        else if (Mode == PenSwitchBindingMode.Auto && _kind == PenSwitchKind.PenButton)
            CurrentPlainLabel = _penButtonIndex == 1
                ? Localizer.Te("tablet.pen.default_right_click", "Default (right click)")
                : Localizer.Te("tablet.pen.default_middle_click", "Default (middle click)");
        else if (Mode == PenSwitchBindingMode.Auto && _kind == PenSwitchKind.Eraser)
            CurrentPlainLabel = Localizer.Te("tablet.eraser.default_action", "Default (erase)");
        OnPropertyChanged(nameof(ShowChooseAction));
        OnPropertyChanged(nameof(CardLabel));
    }

    /// <summary>V35 #342b (Digital Groceries' mockup, 17 Dec 2026): the Pen page's green box. A radial menu reads "Radial menu:" with
    /// every slice on the next line ("Undo, Redo, Copy, Paste…": the box keeps two lines and ends a longer list in "…").</summary>
    public string CardLabel
    {
        get
        {
            // V36 item 68: a pen button whose own press is turned Off reads OFF, as the Long / Double press box does
            if (_kind == PenSwitchKind.PenButton && MainIsOn != null && !MainIsOn()) return ScreenOffText;
            // V35 #358: an application action picked in the menu shows its name ("Undo"), as on an ExpressKey
            if (MainName != null && AuxKeyBinding.ReadBinding(_store) is { Kind: AuxKind.Keyboard }) return MainName;
            if (!RadialMenuBinding.Is(_store) || RadialMenuBinding.IsPaletteOnly(_store)) return CurrentPlainLabel;
            var menu = RadialMenuJson.Parse(RadialMenuBinding.ReadMenuJson(_store));
            var names = menu.Slices.Where(sl => sl.IsSet && !string.IsNullOrWhiteSpace(sl.Label)).Select(sl => sl.Label).ToList();
            var title = Localizer.Te("radial.title", "Radial menu");
            return names.Count == 0 ? title : title + ":\n" + string.Join(", ", names);
        }
    }

    [RelayCommand]
    private Task ChooseAction() => _chooseAction?.Invoke(this) ?? Task.CompletedTask;

    // ── Long press and double press (V35 #342 jhalmos; #342b Digital Groceries' own mockup, 17 Dec 2026) ──────────────────────
    // Each has an Off/On switch and a button that chooses its action. Turning a switch Off keeps the action for later.
    private bool _switchQuiet;

    /// <summary>The button's second action on a long press (Unbound: none chosen yet).</summary>
    [ObservableProperty] private AuxBinding _longPress = AuxBinding.Unbound;
    [ObservableProperty] private bool _longPressOn;
    /// <summary>The button's second action on a double press (Unbound: none chosen yet).</summary>
    [ObservableProperty] private AuxBinding _doublePress = AuxBinding.Unbound;
    [ObservableProperty] private bool _doublePressOn;
    /// <summary>V36 item 79: the button's third action on a triple press (Unbound: none chosen yet).</summary>
    [ObservableProperty] private AuxBinding _triplePress = AuxBinding.Unbound;
    [ObservableProperty] private bool _triplePressOn;

    /// <summary>Opens the editor for the long-press / double-press / triple-press action (set by the page); null hides the switches.</summary>
    public Func<PenSwitchRowViewModel, Task>? ChooseLongPressAsync { get; set; }
    public Func<PenSwitchRowViewModel, Task>? ChooseDoublePressAsync { get; set; }
    public Func<PenSwitchRowViewModel, Task>? ChooseTriplePressAsync { get; set; }
    /// <summary>Turns a switch On or Off (set by the page): (row, on).</summary>
    public Func<PenSwitchRowViewModel, bool, Task>? SetLongPressOnAsync { get; set; }
    public Func<PenSwitchRowViewModel, bool, Task>? SetDoublePressOnAsync { get; set; }
    public Func<PenSwitchRowViewModel, bool, Task>? SetTriplePressOnAsync { get; set; }

    public bool ShowLongPress => _kind == PenSwitchKind.PenButton && ChooseLongPressAsync != null && ShowChooseAction;
    public bool ShowDoublePress => _kind == PenSwitchKind.PenButton && ChooseDoublePressAsync != null && ShowChooseAction
        && PenDoublePress.Offered(_store);
    public bool ShowTriplePress => _kind == PenSwitchKind.PenButton && ChooseTriplePressAsync != null && ShowChooseAction
        && PenTriplePress.Offered(_store);

    public string LongPressHeading => Localizer.Te("tablet.pen.long_press_heading", "Long press Pen button");
    public string LongPressButtonText => Localizer.Te("tablet.pen.long_press_button", "Long press…");
    public string DoublePressHeading => Localizer.Te("tablet.pen.double_press_heading", "Double press Pen button");
    public string DoublePressButtonText => Localizer.Te("tablet.pen.double_press_button", "Double press…");
    public string TriplePressHeading => Localizer.Te("tablet.pen.triple_press_heading", "Triple press Pen button");
    public string TriplePressButtonText => Localizer.Te("tablet.pen.triple_press_button", "Triple press…");
    public string SwitchOffText => Localizer.Te("tablet.switch.off", "Off");
    public string SwitchOnText => Localizer.Te("tablet.switch.on", "On");
    /// <summary>The chosen action, for the buttons' tooltips ("Long press: Floating keyboard").</summary>
    public string LongPressLabel => Localizer.Te("tablet.pen.long_press", "Long press: {0}").Replace("{0}",
        LongPress.IsBound ? AuxKeyBinding.Describe(LongPress) : Localizer.Te("tablet.pen.double_press_off", "Off"), StringComparison.Ordinal);
    public string DoublePressLabel => Localizer.Te("tablet.pen.double_press", "Double press: {0}").Replace("{0}",
        DoublePress.IsBound ? AuxKeyBinding.Describe(DoublePress) : Localizer.Te("tablet.pen.double_press_off", "Off"), StringComparison.Ordinal);
    public string TriplePressLabel => Localizer.Te("tablet.pen.triple_press", "Triple press: {0}").Replace("{0}",
        TriplePress.IsBound ? AuxKeyBinding.Describe(TriplePress) : Localizer.Te("tablet.pen.double_press_off", "Off"), StringComparison.Ordinal);

    /// <summary>V35 #342c (Digital Groceries' second mockup, 17 Dec 2026; "Yes the screens should show the current chosen action"; "When a
    /// switch is Off, the screen shows 'OFF'"): the small green screen beside each switch.</summary>
    public string LongPressScreen => LongPressOn && LongPress.IsBound ? LongName ?? AuxKeyBinding.Describe(LongPress) : ScreenOffText;
    public string DoublePressScreen => DoublePressOn && DoublePress.IsBound ? DoubleName ?? AuxKeyBinding.Describe(DoublePress) : ScreenOffText;
    public string TriplePressScreen => TriplePressOn && TriplePress.IsBound ? TripleName ?? AuxKeyBinding.Describe(TriplePress) : ScreenOffText;
    /// <summary>V35 #358: the names of the application actions picked for each press (null: none, the keys are shown).</summary>
    public string? MainName { get; set; }
    public string? LongName { get; set; }
    public string? DoubleName { get; set; }
    public string? TripleName { get; set; }
    public static string ScreenOffText => Localizer.Te("tablet.pen.screen_off", "OFF");

    partial void OnLongPressChanged(AuxBinding value) { OnPropertyChanged(nameof(LongPressLabel)); OnPropertyChanged(nameof(LongPressScreen)); }
    partial void OnDoublePressChanged(AuxBinding value) { OnPropertyChanged(nameof(DoublePressLabel)); OnPropertyChanged(nameof(DoublePressScreen)); }
    partial void OnTriplePressChanged(AuxBinding value) { OnPropertyChanged(nameof(TriplePressLabel)); OnPropertyChanged(nameof(TriplePressScreen)); }

    partial void OnLongPressOnChanged(bool value)
    {
        OnPropertyChanged(nameof(LongPressScreen));
        if (_switchQuiet || SetLongPressOnAsync == null) return;
        _ = SetLongPressOnAsync(this, value);
    }

    partial void OnDoublePressOnChanged(bool value)
    {
        OnPropertyChanged(nameof(DoublePressScreen));
        if (_switchQuiet || SetDoublePressOnAsync == null) return;
        _ = SetDoublePressOnAsync(this, value);
    }

    partial void OnTriplePressOnChanged(bool value)
    {
        OnPropertyChanged(nameof(TriplePressScreen));
        if (_switchQuiet || SetTriplePressOnAsync == null) return;
        _ = SetTriplePressOnAsync(this, value);
    }

    /// <summary>Shows what is stored, without applying anything.</summary>
    public void ShowPresses(AuxBinding longPress, bool longOn, AuxBinding doublePress, bool doubleOn,
        AuxBinding? triplePress = null, bool tripleOn = false)
    {
        _switchQuiet = true;
        try
        {
            LongPress = longPress;
            LongPressOn = longOn && longPress.IsBound;
            DoublePress = doublePress;
            DoublePressOn = doubleOn && doublePress.IsBound;
            var tp = triplePress ?? AuxBinding.Unbound;
            TriplePress = tp;
            TriplePressOn = tripleOn && tp.IsBound;
        }
        finally { _switchQuiet = false; }
    }

    /// <summary>Call after setting the callbacks.</summary>
    public void RefreshDoublePress()
    {
        OnPropertyChanged(nameof(ShowDoublePress));
        OnPropertyChanged(nameof(ShowTriplePress));
        OnPropertyChanged(nameof(ShowLongPress));
    }

    // ── V35 #358 (the owner, 17 Dec 2026: "They should work just like they do in the ExperessKeys"): Change…, Long press… and
    // Double press… open the ExpressKey menu: the application's actions (when one is chosen), Edit…, Clear, Turn off / Turn on. ──

    /// <summary>The action list of the application chosen in the Application row (null on All, or an app without one).</summary>
    public AppActionList? Actions { get; set; }
    public Func<PenSwitchRowViewModel, PenPress, AppAction, Task>? ChooseAppActionAsync { get; set; }
    public Func<PenSwitchRowViewModel, PenPress, Task>? ClearPressAsync { get; set; }

    /// <summary>The menu's "{App} actions" heading.</summary>
    public string ActionsHeader => Actions == null ? "" : Localizer.Te("tablet.key.actions", "{app} actions").Replace("{app}", Actions.App);

    public Task ChooseAppAction(PenPress press, AppAction action) =>
        CanEdit && ChooseAppActionAsync != null ? ChooseAppActionAsync(this, press, action) : Task.CompletedTask;

    /// <summary>Something is set for this press, so Clear can empty it (as on an ExpressKey).</summary>
    public bool CanClearPress(PenPress press) => CanEdit && ClearPressAsync != null && press switch
    {
        PenPress.Long => LongPress.IsBound,
        PenPress.Double => DoublePress.IsBound,
        PenPress.Triple => TriplePress.IsBound,
        _ => _store != null,
    };

    public Task ClearPress(PenPress press) => CanClearPress(press) ? ClearPressAsync!(this, press) : Task.CompletedTask;

    /// <summary>The press is On (the button's own press has no Off).</summary>
    public bool IsPressOn(PenPress press) => press switch { PenPress.Long => LongPressOn, PenPress.Double => DoublePressOn, PenPress.Triple => TriplePressOn, _ => MainIsOn?.Invoke() ?? true };

    /// <summary>V36 item 57 (the owner's Pen page mockup, 24 Dec 2026): the Eraser has no Off/On switch on the page any more; its menu's
    /// Turn off / Turn on turns the whole eraser off and on (the owner: "the same preset options as the ExpressKeys including On or Of").
    /// Set by the page for the Eraser row and, since V36 item 68, for each pen button's own press; null = the press has no Off.</summary>
    public Func<bool>? MainIsOn { get; set; }
    public Func<PenSwitchRowViewModel, bool, Task>? SetMainOnAsync { get; set; }

    /// <summary>"Turn off" on an On press, "Turn on" on an Off one (the ExpressKeys' words).</summary>
    public string ToggleHeader(PenPress press) => Localizer.Te(IsPressOn(press) ? "tablet.expresskeys.key_turn_off" : "tablet.expresskeys.key_turn_on",
        IsPressOn(press) ? "Turn off" : "Turn on");

    /// <summary>Long press, Double press and (V36 item 68) the button's own press can all be turned off and on from the menu.</summary>
    public bool CanTogglePress(PenPress press) => CanEdit && press switch
    {
        PenPress.Long => SetLongPressOnAsync != null,
        PenPress.Double => SetDoublePressOnAsync != null,
        PenPress.Triple => SetTriplePressOnAsync != null,
        _ => SetMainOnAsync != null,
    };

    public Task TogglePress(PenPress press) => !CanTogglePress(press) ? Task.CompletedTask : press switch
    {
        PenPress.Long => SetLongPressOnAsync!(this, !LongPressOn),
        PenPress.Double => SetDoublePressOnAsync!(this, !DoublePressOn),
        PenPress.Triple => SetTriplePressOnAsync!(this, !TriplePressOn),
        _ => SetMainOnAsync!(this, !IsPressOn(PenPress.Main)),
    };

    [RelayCommand]
    private Task ChooseLongPress() => ChooseLongPressAsync?.Invoke(this) ?? Task.CompletedTask;

    [RelayCommand]
    private Task ChooseDoublePress() => ChooseDoublePressAsync?.Invoke(this) ?? Task.CompletedTask;

    [RelayCommand]
    private Task ChooseTriplePress() => ChooseTriplePressAsync?.Invoke(this) ?? Task.CompletedTask;

    private static string? GetPluginFriendlyName(string? path) =>
        path == null ? null : AppInfo.PluginManager.GetFriendlyName(path);

    private bool CanSetAuto => CanEdit && Mode != PenSwitchBindingMode.Auto;

    [RelayCommand(CanExecute = nameof(CanSetAuto))]
    private Task SetAuto() =>
        _applyAsync(_kind, _penButtonIndex, PenSwitchBinding.MakeAdaptiveBinding(_kind, _penButtonIndex));
}
