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

    partial void OnModeChanged(PenSwitchBindingMode value)
    {
        OnPropertyChanged(nameof(IsRecommended));
        OnPropertyChanged(nameof(IsNotRecommended));
        OnPropertyChanged(nameof(ShowUseAdaptive));
        SetAutoCommand.NotifyCanExecuteChanged();
    }

    partial void OnCanEditChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowChooseAction));
        OnPropertyChanged(nameof(ShowUseAdaptive));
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
        else if (HoldKeyboardBinding.Is(store))   // V29 #160
            CurrentPlainLabel = Localizer.Te("tablet.pen.hold_keyboard_label", "Right click; hold for the keyboard");
        else if (AuxKeyBinding.ReadBinding(store) is { IsBound: true } action)
            CurrentPlainLabel = AuxKeyBinding.Describe(action);
        else if (Mode == PenSwitchBindingMode.Auto && _kind == PenSwitchKind.PenButton)
            CurrentPlainLabel = _penButtonIndex == 1
                ? Localizer.Te("tablet.pen.default_right_click", "Default (right click)")
                : Localizer.Te("tablet.pen.default_middle_click", "Default (middle click)");
        else if (Mode == PenSwitchBindingMode.Auto && _kind == PenSwitchKind.Eraser)
            CurrentPlainLabel = Localizer.Te("tablet.eraser.default_action", "Default (erase)");
        OnPropertyChanged(nameof(ShowChooseAction));
    }

    [RelayCommand]
    private Task ChooseAction() => _chooseAction?.Invoke(this) ?? Task.CompletedTask;

    // ── Double press (V35 #342, jhalmos) ─────────────────────────────────────────
    /// <summary>The button's second action on a double press (Unbound = Off). Set by the page after building the row.</summary>
    [ObservableProperty] private AuxBinding _doublePress = AuxBinding.Unbound;
    /// <summary>Opens the editor for the second action (set by the page); null hides the row.</summary>
    public Func<PenSwitchRowViewModel, Task>? ChooseDoublePressAsync { get; set; }
    /// <summary>Pen buttons only, and not the radial menu button (it has its own double press: the colour palette).</summary>
    public bool ShowDoublePress => _kind == PenSwitchKind.PenButton && ChooseDoublePressAsync != null && ShowChooseAction
        && PenDoublePress.Offered(_store);
    public string DoublePressLabel => Localizer.Te("tablet.pen.double_press", "Double press: {0}").Replace("{0}",
        DoublePress.IsBound ? AuxKeyBinding.Describe(DoublePress) : Localizer.Te("tablet.pen.double_press_off", "Off"), StringComparison.Ordinal);
    public string DoublePressButtonText => Localizer.Te("tablet.pen.double_press_button", "Double press…");
    partial void OnDoublePressChanged(AuxBinding value) => OnPropertyChanged(nameof(DoublePressLabel));
    /// <summary>Call after setting <see cref="ChooseDoublePressAsync"/>.</summary>
    public void RefreshDoublePress() => OnPropertyChanged(nameof(ShowDoublePress));

    [RelayCommand]
    private Task ChooseDoublePress() => ChooseDoublePressAsync?.Invoke(this) ?? Task.CompletedTask;

    private static string? GetPluginFriendlyName(string? path) =>
        path == null ? null : AppInfo.PluginManager.GetFriendlyName(path);

    private bool CanSetAuto => CanEdit && Mode != PenSwitchBindingMode.Auto;

    [RelayCommand(CanExecute = nameof(CanSetAuto))]
    private Task SetAuto() =>
        _applyAsync(_kind, _penButtonIndex, PenSwitchBinding.MakeAdaptiveBinding(_kind, _penButtonIndex));
}
