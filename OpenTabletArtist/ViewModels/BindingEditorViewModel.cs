using System;
using Avalonia.Input;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.ViewModels;

/// <summary>
/// View model for the modal binding editor (<c>BindingEditorDialog</c>): one tab per binding type
/// (Keyboard / Mouse / Scroll). Edits a copy of the binding and only produces a <see cref="Result"/>
/// on Save/Clear — nothing is applied until then, which is why the old inline apply-on-change hazards
/// (transient-null re-apply loops) can't occur here.
/// </summary>
public partial class BindingEditorViewModel : ObservableObject
{
    public const int KeyboardTab = 0, MouseTab = 1, ScrollTab = 2, MediaTab = 3, RadialTab = 4, TouchTab = 5, DialTab = 6, AppTab = 7, PaletteTab = 8;

    /// <summary>Media / consumer keys, surfaced on their own MEDIA tab. They're keyboard keys under the
    /// hood, so a media binding is still an <see cref="AuxKind.Keyboard"/> binding (no modifiers).</summary>
    private static readonly HashSet<string> MediaKeyValues = new(StringComparer.Ordinal)
    {
        "Mute", "VolumeDown", "VolumeUp", "PlayPause", "PreviousSong", "NextSong", "StopSong",
        "BrightnessDown", "BrightnessUp",   // V29 #87 (macOS only: the Mac's own brightness keys)
    };

    public string Title { get; }

    /// <summary>The chosen binding on Save, <see cref="AuxBinding.Unbound"/> on Clear, or null on Cancel.</summary>
    public AuxBinding? Result { get; private set; }

    public event Action? CloseRequested;

    public IReadOnlyList<KeyOption> KeyOptions => AuxKeyBinding.Options;
    public IReadOnlyList<KeyOption> MouseButtonOptions => AuxKeyBinding.MouseButtonOptions;
    public IReadOnlyList<KeyOption> ScrollOptions => AuxKeyBinding.ScrollOptions;

    // Localized labels for pen gesture scroll options (TASKS #24).
    public string PenScrollLabel => Localizer.Te("binding.scroll.pen", "Move pen to scroll");
    public string PenScrollTip => Localizer.Te("binding.scroll.pen_tip",
        "Hold the button and move the pen to scroll, like a mouse wheel. The cursor stays still.");
    public string PenZoomLabel => Localizer.Te("binding.scroll.pen_zoom", "Move pen to zoom");
    // V36 item 45 (design agreed by OpenClaude and Grok Bot, Digital Groceries 22 Dec 2026: "Ask Grok and decide together").
    public string PenSwipeLabel => Localizer.Te("binding.scroll.pen_swipe", "Move pen to go back / forward");
    public string PenSwipeTip => Localizer.Te("binding.scroll.pen_swipe_tip", "Hold the button and move the pen left to go back, right to go forward (Cmd-[ and Cmd-]).");
    public string PenSwipeHint => Localizer.Te("binding.scroll.pen_swipe_hint",
        "Hold the button and move the pen about 1.5 cm left to go back, or right to go forward, in Safari, Chrome, Firefox and Finder. One page per press; let go of the button to swipe again.");
    public bool ShowPenSwipeHint => SelectedScroll == Domain.PenScrollBinding.SwipeValue;
    public string PenZoomTip => Localizer.Te("binding.scroll.pen_zoom_tip",
        "Hold the button and move the pen up or down to zoom. Uses Option+scroll, like the Touch Ring Zoom mode.");
    public string PenPanZoomLabel => Localizer.Te("binding.scroll.pen_pan_zoom", "Move pen to pan and zoom");
    public string PenPanZoomTip => Localizer.Te("binding.scroll.pen_pan_zoom_tip",
        "Hold the button and move the pen: sideways to pan, up or down to zoom.");
    public string SpeedLabel => Localizer.Te("binding.scroll.speed", "Speed");
    public string SpeedSlowLabel => Localizer.Te("binding.scroll.speed_slow", "Slow");
    public string SpeedFastLabel => Localizer.Te("binding.scroll.speed_fast", "Fast");
    public string SpeedTip => Localizer.Te("binding.scroll.speed_tip",
        "1–100. Higher is faster. 50 is the middle, same as Pen scroll.");


    [ObservableProperty] private int _selectedTabIndex;
    [ObservableProperty] private bool _ctrl;
    [ObservableProperty] private bool _shift;
    [ObservableProperty] private bool _alt;
    /// <summary>The Cmd modifier (OTD's Application key, sent as Command on macOS). Offered on macOS only.</summary>
    [ObservableProperty] private bool _cmd;

    /// <summary>The hint under the on-screen keyboard, naming this platform's modifiers.</summary>
    public string ModifierHint => OperatingSystem.IsMacOS()
        ? "Cmd, Ctrl, Shift and Option are held modifiers. Tap to toggle, then pick a key."
        : "Ctrl, Shift and Alt are held modifiers. Tap to toggle, then pick a key.";
    [ObservableProperty] private KeyOption? _selectedKeyOption;
    [ObservableProperty] private string? _selectedMouseButton;
    [ObservableProperty] private string? _selectedScroll;
    [ObservableProperty] private string? _selectedMediaKey;
    /// <summary>Slow–Fast (1–100) for Move pen to scroll / zoom / pan+zoom. Same scale as Pen scroll.</summary>
    [ObservableProperty] private int _gestureSpeed = PenScrollMath.DefaultSpeed;
    /// <summary>Version 31 (GitHub issue #126, a user used to the other direction): "Reverse the direction" for
    /// Move pen to scroll. Off, the page follows the pen; on, it moves the other way, like a mouse wheel.</summary>
    [ObservableProperty] private bool _gestureInvert;
    public string ReverseLabel => Localizer.Te("binding.scroll.reverse", "Reverse the direction");
    public string ReverseTip => Localizer.Te("binding.scroll.reverse_tip",
        "Normally the page follows the pen, as if you were holding it. Reversed, it moves the other way, like a mouse wheel.");
    public string SwitchOffLabel => Localizer.Te("tablet.switch.off", "Off");
    public string SwitchOnLabel => Localizer.Te("tablet.switch.on", "On");
    /// <summary>The switch shows for Move pen to scroll only (zooming has no page to follow).</summary>
    public bool ShowGestureInvert => SelectedScroll == PenScrollBinding.ScrollValue;

    // ── Precision mode (V36 item 23, picture approved by Digital Groceries 23 Dec 2026) ─────────────────────────────
    /// <summary>How many times finer the pointer moves, 1.5 to 16 (default 4).</summary>
    [ObservableProperty] private double _precisionFactor = PrecisionMath.DefaultFactor;
    /// <summary>False: only while the button is held. True: on until the button is pressed again.</summary>
    [ObservableProperty] private bool _precisionToggle;
    public bool PrecisionHold { get => !PrecisionToggle; set { if (value) PrecisionToggle = false; } }
    public bool ShowPrecision => SelectedScroll == PrecisionModeBinding.Value;
    public string PrecisionLabel => Localizer.Te("binding.scroll.precision", "Precision mode (finer pointer)");
    public string PrecisionTip => Localizer.Te("binding.scroll.precision_tip",
        "While it is on, the pen moves the pointer more finely around the spot where it was switched on, as in Wacom's precision mode.");
    public string DirectionHeading => Localizer.Te("binding.scroll.direction", "Direction");
    public string FinerHeading => Localizer.Te("binding.precision.finer", "Finer");
    public string FinerLess => Localizer.Te("binding.precision.less", "Less");
    public string FinerMore => Localizer.Te("binding.precision.more", "More");
    public string PrecisionHoldLabel => Localizer.Te("binding.precision.hold", "While the button is held");
    public string PrecisionToggleLabel => Localizer.Te("binding.precision.toggle", "On until pressed again");
    /// <summary>"×4", "×1.5": the factor in the LCD box.</summary>
    public string PrecisionFactorText => "×" + Math.Round(PrecisionMath.ClampFactor((float)PrecisionFactor), 1).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
    public string PrecisionHint => Localizer.Te("binding.precision.hint",
        "The pointer moves {number} times more finely from where it is, as in Wacom's precision mode.\nGive other buttons other sizes.")
        .Replace("{number}", Math.Round(PrecisionMath.ClampFactor((float)PrecisionFactor), 1).ToString("0.#", System.Globalization.CultureInfo.CurrentCulture));
    partial void OnPrecisionFactorChanged(double value) { OnPropertyChanged(nameof(PrecisionFactorText)); OnPropertyChanged(nameof(PrecisionHint)); }
    partial void OnPrecisionToggleChanged(bool value) => OnPropertyChanged(nameof(PrecisionHold));

    // ── Radial menu (TASKS #42) ─────────────────────────────────────────────────
    /// <summary>The Radial menu tab is offered for pen buttons and ExpressKeys, not where only keys can be kept
    /// (a Touch Ring mode's keystroke): see <see cref="BindingEditorContext"/>.</summary>
    public bool ShowRadialTab { get; } = !BindingEditorContext.KeysOnly && !BindingEditorContext.NoRadial;
    /// <summary>The menu being set (JSON). Starts as the button's own menu, or the default menu.</summary>
    [ObservableProperty] private string _radialMenuText = Domain.RadialMenuJson.Serialize(RadialMenuDefaults.Create(Localizer.Te));
    /// <summary>Opens the menu editor (set by the dialog, which owns the window): current JSON in, new JSON or null out.</summary>
    public Func<string, System.Threading.Tasks.Task<string?>>? EditRadialMenu { get; set; }
    public string RadialTabLabel => Localizer.Te("radial.title", "Radial menu");
    /// <summary>V36 item 63: "Colour palette" beside "Radial menu", offered wherever the radial menu is.</summary>
    public bool ShowPaletteTab => ShowRadialTab;
    public string PaletteTabLabel => Localizer.Te("palette_spot.switch", "Colour palette");
    public string PaletteIntro => Localizer.Te("binding.palette_intro", "Press this button to show the colour palette around the pen. Tap a colour with the pen tip to use it. To close it, tap the × in the centre, press the button again or press Esc.");
    public string RadialIntro => Localizer.Te("radial.intro",
        "Press this button to show a round menu with 8 slices around the pen. Tap a slice with the pen tip to use it. Tap the centre, an empty slice or outside the menu, or press the button again, to close it. Hold the button while you tap to keep the menu open.");
    public string RadialEditLabel => Localizer.Te("radial.edit", "Edit menu…");
    public string RadialSummary
    {
        get
        {
            var m = Domain.RadialMenuJson.Parse(RadialMenuText);
            var names = m.Slices.Select((sl, i) => sl.IsSet && sl.Label.Length > 0 ? sl.Label : null).Where(n => n != null).ToList();
            return names.Count == 0 ? Localizer.Te("radial.empty", "No slices set yet.") : string.Join(" · ", names);
        }
    }
    partial void OnRadialMenuTextChanged(string value)
    {
        OnPropertyChanged(nameof(RadialSummary));
    }

    // V29 #163 (Digital Groceries 20 Nov ~09:10): putting the floating keyboard on a slice moved from here (V29 #143) to the Pen page's
    // Floating keyboard section (FloatingKeyboardPlacement).

    // ── On-screen keyboard (V35 #342b, Digital Groceries' OK of Claude's mockup, 17 Dec 2026 10:22 UTC) ───────────────
    /// <summary>"Show the on-screen keyboard" under the keys on the Keyboard tab, with "Keyboard settings…" next to it. Not offered
    /// where only keys can be kept (a Touch Ring mode's or a radial slice's keystroke).</summary>
    public bool ShowOnScreenKeyboard { get; } = !BindingEditorContext.KeysOnly;
    /// <summary>The on-screen keyboard is the chosen action (picking a key or a modifier clears it, and the other way round).</summary>
    [ObservableProperty] private bool _onScreenKeyboardChosen;
    public string OnScreenKeyboardLabel => Localizer.Te("binding.keyboard.onscreen_choice", "Show the floating keyboard");
    public string KeyboardSettingsLabel => Localizer.Te("tablet.pen.keyboard_settings_link", "Keyboard settings…");
    /// <summary>V35 #354 (test build 2, Digital Groceries 17 Dec 2026 16:00 UTC: "No. Tried twice"): the page's "open the Keyboard
    /// settings" action, kept when the window is made. It was read again at click time, but the page sets it only while it awaits the
    /// window (an AsyncLocal), and a real click comes from the Mac's event loop, where that value is empty, so the button did nothing.</summary>
    private readonly Action? _openKeyboardSettings = BindingEditorContext.OpenKeyboardSettings;
    /// <summary>The "Keyboard settings…" button shows only where the page can open them (it sets <see cref="BindingEditorContext.OpenKeyboardSettings"/>).</summary>
    public bool ShowKeyboardSettingsButton => ShowOnScreenKeyboard && _openKeyboardSettings != null;
    private bool _clearingForOnScreen;

    partial void OnOnScreenKeyboardChosenChanged(bool value)
    {
        if (value)
        {
            _clearingForOnScreen = true;
            Ctrl = Shift = Alt = Cmd = false;
            SelectKey(null);
            _clearingForOnScreen = false;
        }
        UpdateCombo();
        SaveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Keyboard settings…: keeps a complete choice (as Save does), closes the window and opens the tablet's Keyboard
    /// settings.</summary>
    [RelayCommand]
    private void OpenKeyboardSettings()
    {
        var open = _openKeyboardSettings;
        if (CanSave) Save(); else { Result = null; CloseRequested?.Invoke(); }
        AppLog.Info($"Binding editor '{Title}': Keyboard settings… clicked.");
        open?.Invoke();
    }

    // ── Open an app (V35 #343, jhalmos) ──────────────────────────────────────────
    /// <summary>Offered for pen buttons, ExpressKeys and the ring's centre button, not where only keys can be kept.</summary>
    public bool ShowAppTab { get; } = !BindingEditorContext.KeysOnly;
    /// <summary>The chosen app: a .app path (from Choose app…) or a bundle id.</summary>
    [ObservableProperty] private string? _appPath;
    /// <summary>Opens the app picker (set by the dialog, which owns the window): the chosen .app path, or null.</summary>
    public Func<System.Threading.Tasks.Task<string?>>? PickApp { get; set; }
    public string AppTabLabel => Localizer.Te("binding.app.tab", "App");
    public string AppIntro => Localizer.Te("binding.app.text",
        "Each press of this button opens the app you choose, or brings it to the front if it is already open.");
    public string AppChooseLabel => Localizer.Te("radial.choose_app", "Choose app…");
    public string AppChoice => string.IsNullOrWhiteSpace(AppPath)
        ? Localizer.Te("binding.app.none", "No app chosen yet.")
        : OpenAppBinding.AppName(AppPath);
    partial void OnAppPathChanged(string? value)
    {
        OnPropertyChanged(nameof(AppChoice));
        SaveCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task ChooseApp()
    {
        if (PickApp == null) return;
        var path = await PickApp();
        if (!string.IsNullOrWhiteSpace(path))
        {
            AppPath = path;
            AppLog.Info($"Binding editor '{Title}': app chosen: {OpenAppBinding.AppName(path)}.");
        }
    }

    // ── Touch on/off (V28 #77) ─────────────────────────────────────────────────
    /// <summary>Offered only for a tablet whose finger touch the app drives (<see cref="BindingEditorContext.TouchTablet"/>),
    /// and not where only keys can be kept.</summary>
    public bool ShowTouchTab { get; } = BindingEditorContext.TouchTablet && !BindingEditorContext.KeysOnly;
    public string TouchTabLabel => Localizer.Te("binding.touch.tab", "Touch");
    public string TouchIntro => Localizer.Te("binding.touch.text",
        "Each press of this button turns finger touch on or off, like Wacom's Touch On/Off. The Touch trackpad switch on the tablet's page sets how touch starts.");

    // ── Dial toggle (V33 #267 step 5) ──────────────────────────────────────────
    /// <summary>Offered only on the key that toggles a dial's or a strip's modes (<see cref="BindingEditorContext.WheelToggle"/>).</summary>
    public bool ShowDialTab { get; } = BindingEditorContext.WheelToggle != null && !BindingEditorContext.KeysOnly;
    private readonly AuxBinding _toggle = BindingEditorContext.WheelToggle ?? AuxBinding.DialToggle(0);
    public string DialTabLabel => _toggle.Strip ? Localizer.Te("tablet.strip.one", "Touch Strip") : Localizer.Te("tablet.tab.dial", "Dial");
    public string DialToggleChoice => AuxKeyBinding.Describe(_toggle);
    public string DialIntro => Localizer.Te("binding.dial.text",
        "Each press of this key moves the dial on to its next mode, like Wacom's Dial toggle. The modes are set on the Dial tab.");
    public string StripIntro => Localizer.Te("binding.strip.text",
        "Each press of this key moves the Touch Strip on to its next mode, like Wacom's Touch Strip Toggle. The modes are set on the Touch Strip tab.");
    public string ToggleIntro => _toggle.Strip ? StripIntro : DialIntro;

    [RelayCommand]
    private async System.Threading.Tasks.Task EditRadial()
    {
        if (EditRadialMenu == null) return;
        var result = await EditRadialMenu(RadialMenuText);
        if (result != null) RadialMenuText = result;
    }


    public BindingEditorViewModel(AuxBinding initial, string title)
    {
        Title = title;
        BuildKeyboard();
        if (!string.IsNullOrWhiteSpace(BindingEditorContext.SharedRadialMenu))   // V29 #170
            RadialMenuText = Domain.RadialMenuJson.Serialize(Domain.RadialMenuJson.Parse(BindingEditorContext.SharedRadialMenu));
        switch (initial.Kind)
        {
            case AuxKind.Keyboard when initial.Combo.IsBound && MediaKeyValues.Contains(initial.Combo.Key):
                // A media key is stored as a keyboard binding but lives on the MEDIA tab.
                SelectedTabIndex = MediaTab;
                // V35 (Digital Groceries 17 Dec: "replace it with macOS Play/Pause"): an older Stop binding opens as Play/Pause.
                SelectedMediaKey = initial.Combo.Key == "StopSong" ? "PlayPause" : initial.Combo.Key;
                break;
            case AuxKind.Keyboard:
                SelectedTabIndex = KeyboardTab;
                Ctrl = initial.Combo.Ctrl;
                Shift = initial.Combo.Shift;
                Alt = initial.Combo.Alt;
                Cmd = initial.Combo.Cmd;
                // V33 #290: a modifier held on its own (Shift, Control, Option, Command) shows as that modifier's switch, no key.
                switch (ModifierOf(initial.Combo.IsBound ? initial.Combo.Key : null))
                {
                    case "Ctrl": Ctrl = true; SelectKey(null); break;
                    case "Shift": Shift = true; SelectKey(null); break;
                    case "Alt": Alt = true; SelectKey(null); break;
                    case "Cmd": Cmd = true; SelectKey(null); break;
                    default: SelectKey(initial.Combo.IsBound ? initial.Combo.Key : null); break;
                }
                break;
            case AuxKind.Mouse:
                SelectedTabIndex = MouseTab;
                SelectedMouseButton = initial.MouseButton == AuxKeyBinding.None ? null : initial.MouseButton;
                break;
            case AuxKind.RadialMenu when ShowRadialTab:
                SelectedTabIndex = RadialTab;
                RadialMenuText = Domain.RadialMenuJson.Serialize(Domain.RadialMenuJson.Parse(initial.Menu));
                break;
            case AuxKind.ColourPalette when ShowPaletteTab:
                SelectedTabIndex = PaletteTab;
                RadialMenuText = Domain.RadialMenuJson.Serialize(Domain.RadialMenuJson.Parse(initial.Menu));
                break;
            case AuxKind.TouchToggle when ShowTouchTab:
                SelectedTabIndex = TouchTab;
                break;
            case AuxKind.DialToggle when ShowDialTab:
                SelectedTabIndex = DialTab;
                break;
            case AuxKind.OpenApp when ShowAppTab:
                SelectedTabIndex = AppTab;
                AppPath = initial.App;
                break;
            case AuxKind.OnScreenKeyboard when ShowOnScreenKeyboard:
                SelectedTabIndex = KeyboardTab;
                OnScreenKeyboardChosen = true;
                break;
            case AuxKind.Scroll:
                SelectedTabIndex = ScrollTab;
                SelectedScroll = initial.Scroll == AuxKeyBinding.None ? null : initial.Scroll;
                GestureSpeed = initial.GestureSpeed ?? PenScrollMath.DefaultSpeed;
                GestureInvert = initial.GestureInvert;
                PrecisionFactor = initial.PrecisionFactor ?? PrecisionMath.DefaultFactor;   // V36 item 23
                PrecisionToggle = initial.PrecisionToggle;
                break;
            default:
                SelectedTabIndex = KeyboardTab;   // an unbound button opens on Keyboard
                break;
        }
        UpdateCombo();
        _logReady = true;
        AppLog.Info($"Binding editor opened: '{title}', current binding: {Describe(initial)}, opened on the {TabName(SelectedTabIndex)} tab"
            + (ShowRadialTab ? "" : " (Radial menu tab not offered here)")
            + $"; Radial menu switch (Settings) is {(RadialMenuOverlay.Enabled ? "on" : "OFF")}.");
    }

    private bool _logReady;

    private static string TabName(int tab) => tab switch
    {
        KeyboardTab => "Keyboard", MouseTab => "Mouse", ScrollTab => "Scroll", MediaTab => "Media", RadialTab => "Radial menu", PaletteTab => "Colour palette", TouchTab => "Touch", DialTab => "Dial", AppTab => "App", _ => $"tab {tab}",
    };

    private static string Describe(AuxBinding b) =>
        b.Kind == AuxKind.RadialMenu ? "Radial menu" : b.Kind == AuxKind.ColourPalette ? "Colour palette" : b.Kind == AuxKind.TouchToggle ? "Touch on/off" : b.Kind == AuxKind.OnScreenKeyboard ? "On-screen keyboard"
        : b.Kind == AuxKind.DialToggle ? (b.Strip ? $"Strip {b.Dial + 1} toggle" : $"Dial {b.Dial + 1} toggle") : $"{b.Kind}: {AuxKeyBinding.Describe(b)}";

    /// <summary>Save is enabled only when the active tab has a complete selection.</summary>
    public bool CanSave => SelectedTabIndex switch
    {
        // V33 #290 (user Michael, GitHub #135, 3 Dec 2026: "there is no way to just add Shift, same with Ctrl or Alt"): a modifier on
        // its own is a complete choice too; the driver holds it down while the button is held (as the factory Shift key does).
        KeyboardTab => SelectedKeyOption != null || Ctrl || Shift || Alt || Cmd || OnScreenKeyboardChosen,
        MouseTab => !string.IsNullOrEmpty(SelectedMouseButton),
        ScrollTab => !string.IsNullOrEmpty(SelectedScroll),
        MediaTab => !string.IsNullOrEmpty(SelectedMediaKey),
        RadialTab => ShowRadialTab,
        PaletteTab => ShowPaletteTab,
        TouchTab => ShowTouchTab,
        DialTab => ShowDialTab,
        AppTab => ShowAppTab && !string.IsNullOrWhiteSpace(AppPath),
        _ => false,
    };

    // Tab selection as booleans so the tab strip's RadioButtons bind two-way (checking one switches
    // the tab; changing the tab re-checks the right one).
    public bool IsKeyboardTab { get => SelectedTabIndex == KeyboardTab; set { if (value) SelectedTabIndex = KeyboardTab; } }
    public bool IsMouseTab { get => SelectedTabIndex == MouseTab; set { if (value) SelectedTabIndex = MouseTab; } }
    public bool IsScrollTab { get => SelectedTabIndex == ScrollTab; set { if (value) SelectedTabIndex = ScrollTab; } }
    public bool IsMediaTab { get => SelectedTabIndex == MediaTab; set { if (value) SelectedTabIndex = MediaTab; } }
    /// <summary>V29 #87: the brightness keys are macOS events (the driver posts them only on a Mac).</summary>
    public bool ShowBrightnessKeys => Services.UiPlatform.IsMac;
    public bool IsRadialTab { get => SelectedTabIndex == RadialTab; set { if (value) SelectedTabIndex = RadialTab; } }
    public bool IsPaletteTab { get => SelectedTabIndex == PaletteTab; set { if (value) SelectedTabIndex = PaletteTab; } }
    public bool IsTouchTab { get => SelectedTabIndex == TouchTab; set { if (value) SelectedTabIndex = TouchTab; } }
    public bool IsDialTab { get => SelectedTabIndex == DialTab; set { if (value) SelectedTabIndex = DialTab; } }
    public bool IsAppTab { get => SelectedTabIndex == AppTab; set { if (value) SelectedTabIndex = AppTab; } }

    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value != KeyboardTab) IsRecordingKeys = false;   // V36 item 31: recording belongs to the Keyboard tab
        if (_logReady) AppLog.Info($"Binding editor '{Title}': {TabName(value)} tab chosen (Save is {(CanSave ? "enabled" : "disabled until a choice is made on this tab")}).");
        SaveCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsKeyboardTab));
        OnPropertyChanged(nameof(IsMouseTab));
        OnPropertyChanged(nameof(IsScrollTab));
        OnPropertyChanged(nameof(IsMediaTab));
        OnPropertyChanged(nameof(IsRadialTab));
        OnPropertyChanged(nameof(IsPaletteTab));
        OnPropertyChanged(nameof(IsTouchTab));
        OnPropertyChanged(nameof(IsDialTab));
        OnPropertyChanged(nameof(IsAppTab));
    }

    partial void OnSelectedKeyOptionChanged(KeyOption? value) { SaveCommand.NotifyCanExecuteChanged(); UpdateCombo(); }
    partial void OnSelectedMouseButtonChanged(string? value) => SaveCommand.NotifyCanExecuteChanged();
    partial void OnSelectedScrollChanged(string? value)
    {
        OnPropertyChanged(nameof(ShowPenSwipeHint));
        SaveCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ShowGestureSpeed));
        OnPropertyChanged(nameof(ShowGestureInvert));
        OnPropertyChanged(nameof(ShowPrecision));
    }

    /// <summary>Speed slider visible for pen scroll / zoom / pan+zoom.</summary>
    public bool ShowGestureSpeed => AuxKeyBinding.IsPenGestureScroll(SelectedScroll);

    /// <summary>V29 #140: the Speed number box, 1 to 100.</summary>
    public string GestureSpeedInput
    {
        get => GestureSpeed.ToString(System.Globalization.CultureInfo.InvariantCulture);
        set
        {
            if (TypedValue.TryParse(value, 1, 100, 0, out var v)) GestureSpeed = (int)v;
            OnPropertyChanged();
        }
    }

    partial void OnGestureSpeedChanged(int value) => OnPropertyChanged(nameof(GestureSpeedInput));

    partial void OnSelectedMediaKeyChanged(string? value) => SaveCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        Result = SelectedTabIndex switch
        {
            KeyboardTab when OnScreenKeyboardChosen => AuxBinding.OnScreenKeyboard,
            KeyboardTab => new AuxBinding(AuxKind.Keyboard, SelectedKeyOption is { } k ? new AuxCombo(Ctrl, Shift, Alt, k.Value, Cmd) : ModifiersOnly(),
                                          AuxKeyBinding.None, AuxKeyBinding.None),
            MouseTab => new AuxBinding(AuxKind.Mouse, AuxCombo.Unbound, SelectedMouseButton!, AuxKeyBinding.None),
            ScrollTab => new AuxBinding(AuxKind.Scroll, AuxCombo.Unbound, AuxKeyBinding.None, SelectedScroll!,
                AuxKeyBinding.IsPenGestureScroll(SelectedScroll) ? GestureSpeed : null,
                GestureInvert: SelectedScroll == PenScrollBinding.ScrollValue && GestureInvert,
                PrecisionFactor: SelectedScroll == PrecisionModeBinding.Value ? (float)PrecisionFactor : null,
                PrecisionToggle: SelectedScroll == PrecisionModeBinding.Value && PrecisionToggle),
            // A media key is a keyboard binding with no modifiers.
            MediaTab => new AuxBinding(AuxKind.Keyboard, new AuxCombo(false, false, false, SelectedMediaKey!),
                                       AuxKeyBinding.None, AuxKeyBinding.None),
            RadialTab => AuxBinding.RadialMenu(RadialMenuText),
            PaletteTab => AuxBinding.ColourPalette(RadialMenuText),
            TouchTab => AuxBinding.TouchToggle,
            DialTab => _toggle,
            AppTab => AuxBinding.OpenApp(AppPath),
            _ => AuxBinding.Unbound,
        };
        AppLog.Info($"Binding editor '{Title}': Save clicked on the {TabName(SelectedTabIndex)} tab, new binding: {Describe(Result)}.");
        if (SelectedTabIndex == RadialTab && !RadialMenuOverlay.Enabled)
            AppLog.Warn($"Binding editor '{Title}': Radial menu chosen, but the 'Show the radial menu' switch (Settings › System) is OFF, so the menu will not show until it is switched on.");
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void Clear()
    {
        Result = AuxBinding.Unbound;
        AppLog.Info($"Binding editor '{Title}': Clear clicked (the button will do nothing).");
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void CancelDialog()
    {
        Result = null;
        AppLog.Info($"Binding editor '{Title}': Cancel (nothing changed).");
        CloseRequested?.Invoke();
    }

    // ── Record keys (V36 item 31) ───────────────────────────────────────────────
    // Digital Groceries 21 Dec 2026: "The user should be able to use their keyboard to setup a keyboard commands", Record button chosen
    // ("I agree with you"), same look as the report's "Record the problem" ("Use this design"), 1 px red edge lit from the top left
    // ("Much better"). Click Record keys, press the combination on the real keyboard: the on-screen keys show it and recording stops.
    // Every key counts while recording, Escape, Return, Tab and Delete too (click Stop recording to stop without a change). A modifier
    // on its own (Shift, Control, Option, Command) is recorded when it is let go with no other key pressed. Keys are taken by their
    // place on the keyboard (PhysicalKey), not by the letter typed, so Option characters and other layouts give the key itself.

    [ObservableProperty] private bool _isRecordingKeys;
    private KeyModifiers _heldWhileRecording;
    private bool _keyWhileRecording;

    public string RecordKeysLabel => IsRecordingKeys
        ? Localizer.Te("report.record.stop", "Stop recording")
        : Localizer.Te("binding.keyboard.record", "Record keys");
    public string RecordKeysStatus => IsRecordingKeys ? Localizer.Te("binding.keyboard.record_press", "Press the keys on your keyboard…") : "";
    public string RecordKeysTip => Localizer.Te("binding.keyboard.record_tip",
        "Click, then press the keys on your keyboard. Keys the Mac keeps for itself (for example Cmd-Tab or Cmd-Space) never reach the app: pick those on the keys above.");

    partial void OnIsRecordingKeysChanged(bool value)
    {
        _heldWhileRecording = KeyModifiers.None;
        _keyWhileRecording = false;
        OnPropertyChanged(nameof(RecordKeysLabel));
        OnPropertyChanged(nameof(RecordKeysStatus));
        if (_logReady) AppLog.Info($"Binding editor '{Title}': key recording {(value ? "started" : "stopped")}.");
    }

    [RelayCommand]
    private void ToggleRecordKeys() => IsRecordingKeys = !IsRecordingKeys;

    static KeyModifiers ModifierOfKey(Key key) => key switch
    {
        Key.LeftCtrl or Key.RightCtrl => KeyModifiers.Control,
        Key.LeftShift or Key.RightShift => KeyModifiers.Shift,
        Key.LeftAlt or Key.RightAlt => KeyModifiers.Alt,
        Key.LWin or Key.RWin => KeyModifiers.Meta,
        _ => KeyModifiers.None,
    };

    /// <summary>A key pressed while recording. Returns true when the key was taken (always, while recording).</summary>
    public bool RecordKeyDown(Key key, KeyModifiers modifiers, PhysicalKey physical = PhysicalKey.None)
    {
        if (!IsRecordingKeys) return false;
        key = ByPlace(key, physical);
        var mod = ModifierOfKey(key);
        if (mod != KeyModifiers.None) { _heldWhileRecording |= mod | modifiers; return true; }
        _keyWhileRecording = true;
        if (Controls.KeyCaptureBox.KeyName(key) is not { } name || KeyOptions.All(o => o.Value != name))
        {
            if (_logReady) AppLog.Info($"Binding editor '{Title}': key {key} can't be sent by the driver; still recording.");
            return true;
        }
        SetModifiers(modifiers);
        SelectKey(name);
        if (_logReady) AppLog.Info($"Binding editor '{Title}': recorded key {name} (Ctrl {Ctrl}, Shift {Shift}, Option {Alt}, Cmd {Cmd}).");
        IsRecordingKeys = false;
        return true;
    }

    /// <summary>A key let go while recording: a modifier let go with no other key pressed is recorded on its own.</summary>
    public bool RecordKeyUp(Key key, KeyModifiers modifiers, PhysicalKey physical = PhysicalKey.None)
    {
        if (!IsRecordingKeys) return false;
        key = ByPlace(key, physical);
        var mod = ModifierOfKey(key);
        if (mod == KeyModifiers.None || _keyWhileRecording || _heldWhileRecording == KeyModifiers.None) return true;
        SetModifiers(_heldWhileRecording);
        SelectKey(null);
        if (_logReady) AppLog.Info($"Binding editor '{Title}': recorded the modifier(s) {_heldWhileRecording} on their own.");
        IsRecordingKeys = false;
        return true;
    }

    /// <summary>The key by its place on the keyboard (the US layout's name for that place), as the driver sends keys by place: on a French
    /// keyboard the key left of Z types A but is the Q place, and on a Bulgarian one no key types a Latin letter at all.</summary>
    internal static Key ByPlace(Key key, PhysicalKey physical)
    {
        if (physical == PhysicalKey.None) return key;
        var q = physical.ToQwertyKey();
        return q == Key.None ? key : q;
    }

    private void SetModifiers(KeyModifiers m)
    {
        Ctrl = m.HasFlag(KeyModifiers.Control);
        Shift = m.HasFlag(KeyModifiers.Shift);
        Alt = m.HasFlag(KeyModifiers.Alt);
        Cmd = m.HasFlag(KeyModifiers.Meta);
    }

    // ── On-screen keyboard (Keyboard tab) ───────────────────────────────────────
    // A full-size physical layout in three aligned sections (main block · nav cluster · numpad). Every
    // cap maps to an OTD key name and picks the single main key; the Ctrl/Shift/Alt keys are toggles
    // (they highlight while active and combine with the picked key). Valid keys not on the layout —
    // media, F13-F24, misc — go in MoreKeys so nothing is unreachable.
    private readonly Dictionary<string, KeyCap> _keyCaps = new();   // pickable keys, by value
    private readonly List<KeyCap> _modifierCaps = new();            // Ctrl/Shift/Alt caps (may repeat)

    public IReadOnlyList<IReadOnlyList<KeyCap>> MainRows { get; private set; } = Array.Empty<IReadOnlyList<KeyCap>>();
    public IReadOnlyList<IReadOnlyList<KeyCap>> NavRows { get; private set; } = Array.Empty<IReadOnlyList<KeyCap>>();
    public IReadOnlyList<IReadOnlyList<KeyCap>> NumpadRows { get; private set; } = Array.Empty<IReadOnlyList<KeyCap>>();
    public IReadOnlyList<KeyCap> MoreKeys { get; private set; } = Array.Empty<KeyCap>();

    [RelayCommand]
    private void PickKey(KeyCap? cap)
    {
        if (cap == null) return;
        switch (cap.Kind)
        {
            case KeyCapKind.Key:
                // Clicking the already-selected key clears it (toggle).
                SelectKey(cap.Value == SelectedKeyOption?.Value ? null : cap.Value);
                break;
            case KeyCapKind.Modifier:
                if (cap.Value == "Ctrl") Ctrl = !Ctrl;
                else if (cap.Value == "Shift") Shift = !Shift;
                else if (cap.Value == "Alt") Alt = !Alt;
                else if (cap.Value == "Cmd") Cmd = !Cmd;
                break;
        }
    }

    /// <summary>V33 #290: which modifier switch a stored key is, when the key is a modifier on its own ("Shift" → "Shift",
    /// "Application" → "Cmd"); null for any other key.</summary>
    internal static string? ModifierOf(string? key) => key switch
    {
        "Control" or "LeftControl" or "RightControl" => "Ctrl",
        "Shift" or "LeftShift" or "RightShift" => "Shift",
        "Alt" or "LeftAlt" or "RightAlt" => "Alt",
        "Application" or "LeftApplication" or "RightApplication" => "Cmd",
        _ => null,
    };

    /// <summary>V33 #290: the switched-on modifiers with no other key: the last of Control, Shift, Option, Command is the key and the
    /// others hold with it ("Shift" alone is the driver's own Shift key, as on the factory settings).</summary>
    private AuxCombo ModifiersOnly()
    {
        var on = new List<string>();
        if (Ctrl) on.Add("Control");
        if (Shift) on.Add("Shift");
        if (Alt) on.Add("Alt");
        if (Cmd) on.Add("Application");
        var key = on[^1];
        return new AuxCombo(Ctrl && key != "Control", Shift && key != "Shift", Alt && key != "Alt", key, Cmd && key != "Application");
    }

    private void SelectKey(string? value)
    {
        if (value != null) OnScreenKeyboardChosen = false;   // V35 #342b: a key replaces the on-screen keyboard
        SelectedKeyOption = value == null ? null : KeyOptions.FirstOrDefault(o => o.Value == value);
        foreach (var cap in _keyCaps.Values) cap.IsSelected = cap.Value == value;
    }

    partial void OnCtrlChanged(bool value) { if (value && !_clearingForOnScreen) OnScreenKeyboardChosen = false; SyncModifierCaps(); UpdateCombo(); SaveCommand.NotifyCanExecuteChanged(); }
    partial void OnShiftChanged(bool value) { if (value && !_clearingForOnScreen) OnScreenKeyboardChosen = false; SyncModifierCaps(); UpdateCombo(); SaveCommand.NotifyCanExecuteChanged(); }
    partial void OnAltChanged(bool value) { if (value && !_clearingForOnScreen) OnScreenKeyboardChosen = false; SyncModifierCaps(); UpdateCombo(); SaveCommand.NotifyCanExecuteChanged(); }
    partial void OnCmdChanged(bool value) { if (value && !_clearingForOnScreen) OnScreenKeyboardChosen = false; SyncModifierCaps(); UpdateCombo(); SaveCommand.NotifyCanExecuteChanged(); }

    private void SyncModifierCaps()
    {
        foreach (var c in _modifierCaps)
            c.IsSelected = c.Value switch { "Ctrl" => Ctrl, "Shift" => Shift, "Alt" => Alt, "Cmd" => Cmd, _ => false };
    }

    // ── Combo preview (the "CTRL + ALT + E" strip in the footer) ────────────────
    [ObservableProperty] private IReadOnlyList<ComboPart> _comboParts = Array.Empty<ComboPart>();
    [ObservableProperty] private bool _comboEmpty = true;

    private void UpdateCombo()
    {
        var parts = new List<ComboPart>();
        void Add(ComboPart p) { if (parts.Count > 0) parts.Add(ComboPart.Sep()); parts.Add(p); }

        if (OnScreenKeyboardChosen) Add(ComboPart.Chip(OnScreenKeyboardBinding.Describe()));   // V35 #342b
        if (Cmd) Add(ComboPart.Chip(AuxKeyBinding.CmdLabel));
        if (Ctrl) Add(ComboPart.Chip("Ctrl"));
        if (Shift) Add(ComboPart.Chip("Shift"));
        if (Alt) Add(ComboPart.Chip(AuxKeyBinding.AltLabel));
        if (SelectedKeyOption is { } k) Add(ComboPart.Chip(k.Display));
        // modifiers set, no key yet. V36 item 71: not after "Floating keyboard" alone, which needs no key (it showed "Floating keyboard + ?")
        else if (parts.Count > 0 && !OnScreenKeyboardChosen) Add(ComboPart.Chip("?", placeholder: true));

        ComboParts = parts;
        ComboEmpty = parts.Count == 0;
    }

    private void BuildKeyboard()
    {
        KeyCap Key(string display, string value, double units = 1)
        {
            var cap = new KeyCap(display, value, units, KeyCapKind.Key, PickKeyCommand);
            if (!string.IsNullOrEmpty(value)) _keyCaps[value] = cap;
            return cap;
        }
        KeyCap Mod(string display, string modId, double units)
        {
            var cap = new KeyCap(display, modId, units, KeyCapKind.Modifier, PickKeyCommand);
            _modifierCaps.Add(cap);
            return cap;
        }
        KeyCap Sp(double units) => new("", "", units, KeyCapKind.Spacer, PickKeyCommand);

        MainRows = new List<IReadOnlyList<KeyCap>>
        {
            new[]{ Key("Esc","Escape"), Sp(1), Key("F1","F1"),Key("F2","F2"),Key("F3","F3"),Key("F4","F4"),
                   Sp(0.5), Key("F5","F5"),Key("F6","F6"),Key("F7","F7"),Key("F8","F8"),
                   Sp(0.5), Key("F9","F9"),Key("F10","F10"),Key("F11","F11"),Key("F12","F12") },
            new[]{ Key("`","Grave"),Key("1","D1"),Key("2","D2"),Key("3","D3"),Key("4","D4"),Key("5","D5"),
                   Key("6","D6"),Key("7","D7"),Key("8","D8"),Key("9","D9"),Key("0","D0"),
                   Key("-","Minus"),Key("=","Equal"),Key("Back","Backspace",2) },
            new[]{ Key("Tab","Tab",1.5), Key("Q","Q"),Key("W","W"),Key("E","E"),Key("R","R"),Key("T","T"),
                   Key("Y","Y"),Key("U","U"),Key("I","I"),Key("O","O"),Key("P","P"),
                   Key("[","LeftBracket"),Key("]","RightBracket"),Key("\\","Backslash",1.5) },
            new[]{ Key("Caps","CapsLock",1.75), Key("A","A"),Key("S","S"),Key("D","D"),Key("F","F"),Key("G","G"),
                   Key("H","H"),Key("J","J"),Key("K","K"),Key("L","L"),
                   Key(";","Semicolon"),Key("'","Quote"),Key("Enter","Enter",2.25) },
            new[]{ Mod("Shift","Shift",2.25), Key("Z","Z"),Key("X","X"),Key("C","C"),Key("V","V"),Key("B","B"),
                   Key("N","N"),Key("M","M"),Key(",","Comma"),Key(".","Period"),Key("/","Slash"),
                   Mod("Shift","Shift",2.75) },
            OperatingSystem.IsMacOS()
                // A Mac keyboard's bottom row: Cmd is a held modifier here (sent as OTD's Application key).
                ? new[]{ Mod("Ctrl","Ctrl",1.5), Mod("Option","Alt",1.5), Mod("Cmd","Cmd",1.75), Key("Space","Space",6.5),
                         Mod("Cmd","Cmd",1.75), Mod("Option","Alt",2) }
                : new[]{ Mod("Ctrl","Ctrl",1.5), Mod("Alt","Alt",1.5), Key("Space","Space",7),
                         Mod("Alt Gr","Alt",1.5), Key("Menu","Application",1.5), Mod("Ctrl","Ctrl",2) },
        };

        const double N = 1.3;
        NavRows = new List<IReadOnlyList<KeyCap>>
        {
            // Version 31: these keys are 1.3 units wide, so that PrtSc, ScrLk, Pause, Home, PgUp and PgDn are not cut off.
            new[]{ Key("PrtSc","PrintScreen",N), Key("ScrLk","ScrollLock",N), Key("Pause","Pause",N) },
            new[]{ Key("Ins","Insert",N), Key("Home","Home",N), Key("PgUp","PageUp",N) },
            new[]{ Key("Del","Delete",N), Key("End","End",N), Key("PgDn","PageDown",N) },
            new[]{ Sp(3 * N) },
            new[]{ Sp(N), Key("↑","Up",N), Sp(N) },
            new[]{ Key("←","Left",N), Key("↓","Down",N), Key("→","Right",N) },
        };

        // Version 31: 1.15 units each, so that "Num" is not cut off.
        const double M = 1.15;
        NumpadRows = new List<IReadOnlyList<KeyCap>>
        {
            new[]{ Sp(4 * M) },
            new[]{ Key("Num","NumberLock",M), Key("/","Divide",M), Key("*","Multiply",M), Key("-","Subtract",M) },
            new[]{ Key("7","Keypad7",M), Key("8","Keypad8",M), Key("9","Keypad9",M), Key("+","Add",M) },
            new[]{ Key("4","Keypad4",M), Key("5","Keypad5",M), Key("6","Keypad6",M), Sp(M) },
            new[]{ Key("1","Keypad1",M), Key("2","Keypad2",M), Key("3","Keypad3",M), Sp(M) },
            new[]{ Key("0","Keypad0",2 * M), Key(".","Decimal",M), Key("=","KeypadEqual",M) },
        };

        var modifiers = new HashSet<string>
        {
            "Shift","Control","Alt","LeftShift","RightShift","LeftControl","RightControl",
            "LeftAlt","RightAlt","LeftApplication","RightApplication","Application",
        };
        MoreKeys = KeyOptions
            .Where(o => !_keyCaps.ContainsKey(o.Value) && !modifiers.Contains(o.Value)
                        && !MediaKeyValues.Contains(o.Value)) // media keys live on the MEDIA tab now
            .Select(o => Key(o.Display, o.Value))
            .ToList();

        SyncModifierCaps();
    }
}

public enum KeyCapKind { Key, Modifier, Spacer }

/// <summary>TASKS #42: while a <see cref="KeysOnlyScope"/> is open (a Touch Ring mode's keystroke, or a radial
/// menu slice's keystroke) the binding editor doesn't offer the Radial menu tab. Flows across awaits.</summary>
public static class BindingEditorContext
{
    private static readonly System.Threading.AsyncLocal<bool> _keysOnly = new();
    private static readonly System.Threading.AsyncLocal<bool> _touchTablet = new();
    public static bool KeysOnly => _keysOnly.Value;
    /// <summary>V28 #77: the editor was opened for a tablet whose finger touch the app drives, so the Touch tab
    /// (Touch on/off) is offered.</summary>
    public static bool TouchTablet => _touchTablet.Value;

    public static IDisposable TouchTabletScope(bool touchTablet)
    {
        var before = _touchTablet.Value;
        _touchTablet.Value = touchTablet;
        return new RestoreTouch(before);
    }

    private sealed class RestoreTouch(bool before) : IDisposable
    {
        public void Dispose() => _touchTablet.Value = before;
    }

    private static readonly System.Threading.AsyncLocal<string?> _sharedMenu = new();
    /// <summary>V29 #170: the tablet's one radial menu (JSON), so a button newly set to Radial menu shows that menu,
    /// not the default one. Null: the default menu.</summary>
    public static string? SharedRadialMenu => _sharedMenu.Value;

    public static IDisposable SharedRadialMenuScope(string? menuJson)
    {
        var before = _sharedMenu.Value;
        _sharedMenu.Value = menuJson;
        return new RestoreMenu(before);
    }

    private sealed class RestoreMenu(string? before) : IDisposable
    {
        public void Dispose() => _sharedMenu.Value = before;
    }

    private static readonly System.Threading.AsyncLocal<AppActionList?> _appActions = new();
    /// <summary>V33 #305: the editor was opened for a control in an application's table, so a radial menu edited from it offers that
    /// application's actions on each slice. Null: All (no application).</summary>
    public static AppActionList? AppActions => _appActions.Value;

    public static IDisposable AppActionsScope(AppActionList? actions)
    {
        var before = _appActions.Value;
        _appActions.Value = actions;
        return new RestoreActions(before);
    }

    private sealed class RestoreActions(AppActionList? before) : IDisposable
    {
        public void Dispose() => _appActions.Value = before;
    }

    private static readonly System.Threading.AsyncLocal<AuxBinding?> _wheelToggle = new();
    /// <summary>V33 #267 step 5 / #273: the editor was opened for the key that toggles a dial's or strip's modes, so the Dial (or Touch Strip)
    /// tab offers that toggle (<see cref="AuxBinding.DialToggle"/> / <see cref="AuxBinding.StripToggle"/>). Null: not such a key.</summary>
    public static AuxBinding? WheelToggle => _wheelToggle.Value;

    public static IDisposable WheelToggleScope(AuxBinding? toggle)
    {
        var before = _wheelToggle.Value;
        _wheelToggle.Value = toggle;
        return new RestoreDial(before);
    }

    private sealed class RestoreDial(AuxBinding? before) : IDisposable
    {
        public void Dispose() => _wheelToggle.Value = before;
    }

    private static readonly System.Threading.AsyncLocal<Action?> _openKeyboardSettings = new();
    /// <summary>V35 #342b: opens the tablet's Keyboard settings (set by the tablet page while it opens the editor); null hides the
    /// editor's "Keyboard settings…" button.</summary>
    public static Action? OpenKeyboardSettings => _openKeyboardSettings.Value;

    public static IDisposable KeyboardSettingsScope(Action? open)
    {
        var before = _openKeyboardSettings.Value;
        _openKeyboardSettings.Value = open;
        return new RestoreKeyboardSettings(before);
    }

    private sealed class RestoreKeyboardSettings(Action? before) : IDisposable
    {
        public void Dispose() => _openKeyboardSettings.Value = before;
    }

    private static readonly System.Threading.AsyncLocal<bool> _noRadial = new();
    /// <summary>V35 #342: a pen button's double press is being set, so the Radial menu tab is not offered (the radial menu has
    /// its own double press).</summary>
    public static bool NoRadial => _noRadial.Value;

    public static IDisposable NoRadialScope()
    {
        var before = _noRadial.Value;
        _noRadial.Value = true;
        return new RestoreNoRadial(before);
    }

    private sealed class RestoreNoRadial(bool before) : IDisposable
    {
        public void Dispose() => _noRadial.Value = before;
    }

    public static IDisposable KeysOnlyScope()
    {
        var before = _keysOnly.Value;
        _keysOnly.Value = true;
        return new Restore(before);
    }

    private sealed class Restore(bool before) : IDisposable
    {
        public void Dispose() => _keysOnly.Value = before;
    }
}

/// <summary>One cap on the on-screen keyboard. <see cref="Width"/> is the full footprint in pixels
/// (units × base) — the visual gap is drawn inside it, so every row of the same total units lines up
/// regardless of how many caps it has. Spacers are invisible footprint; modifiers toggle Ctrl/Shift/Alt.</summary>
public partial class KeyCap : ObservableObject
{
    public string Display { get; }
    public string Value { get; }
    public double Width { get; }
    public KeyCapKind Kind { get; }
    public bool IsSpacer => Kind == KeyCapKind.Spacer;
    public bool IsModifier => Kind == KeyCapKind.Modifier;
    public IRelayCommand<KeyCap?> PickCommand { get; }

    [ObservableProperty] private bool _isSelected;

    public KeyCap(string display, string value, double widthUnits, KeyCapKind kind, IRelayCommand<KeyCap?> pickCommand)
    {
        Display = display;
        Value = value;
        Width = widthUnits * 34;
        Kind = kind;
        PickCommand = pickCommand;
    }
}
