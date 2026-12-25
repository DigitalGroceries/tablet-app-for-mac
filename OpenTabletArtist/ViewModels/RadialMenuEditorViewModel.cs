using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.ViewModels;

/// <summary>
/// The radial menu editor (TASKS #42): a picture of the 8 slices; click one to set its name and what it does
/// (a keystroke, a mouse click, a submenu or opening an app). Submenus are edited the same way, one ring at a
/// time, up to <see cref="RadialMenuDef.MaxDepth"/> levels. Works on a copy; Save returns the new menu (JSON),
/// Cancel returns null. Every choice is optional and the whole menu can be reset (Digital Groceries: "Art is the ultimate
/// form of customisation").
/// </summary>
public partial class RadialMenuEditorViewModel : ObservableObject
{
    public const int ActNothing = 0, ActKeys = 1, ActClick = 2, ActSubmenu = 3, ActOpen = 4, ActKeyboard = 5;
    private static readonly string[] ActionCodes =
        { RadialActions.None, RadialActions.Keys, RadialActions.Click, RadialActions.Submenu, RadialActions.Open, RadialActions.Keyboard };

    public static readonly string[] ClickValues = { "Left", "Right", "Middle", "DoubleClick" };

    private RadialMenuDef _top;
    private readonly List<int> _path = new();
    private bool _loading;

    public string Title { get; }
    public string? Result { get; private set; }
    public event Action? CloseRequested;

    /// <summary>Opens the keystroke picker (the binding editor, keyboard only); set by the dialog.</summary>
    public Func<AuxBinding, Task<AuxBinding?>>? PickKeystroke { get; set; }
    /// <summary>Opens a file picker for an app; set by the dialog. Returns the .app path or null.</summary>
    public Func<Task<string?>>? PickApp { get; set; }

    /// <summary>V33 #305 (Digital Groceries 3 Dec 2026: "The radial menu needs to have the same options to get assigned program specific commands
    /// (Logic, Reaper and so on) like the expresskeys."): the actions of the application whose table this menu belongs to; null for All
    /// (no application chosen), which hides the "{App} actions…" button, as on an ExpressKey.</summary>
    public AppActionList? Actions { get; }
    public bool HasActions => Actions != null;

    /// <summary>V33 #305: the application whose slices are edited (<see cref="RadialMenuJson.ForApp(RadialMenuDef, string?)"/>), or null for All.
    /// The editor then shows that application's menu and Save keeps only what differs from the one shared menu.</summary>
    public string? AppKey { get; }
    private readonly RadialMenuDef? _full;

    /// <summary>The application key of an action list (its first bundle id), the key a slice's own action is kept under.</summary>
    public static string? KeyFor(AppActionList? actions) => actions?.BundleIds.FirstOrDefault();

    /// <summary>V33 #305: the slice shown is this application's own (not the shared slice), so "Use the All action" is offered.</summary>
    public bool IsOwnSlice => _full != null && AppKey != null && _path.Count == 0
        && _full.Slices[Math.Clamp(SelectedSlice, 0, RadialMenuDef.SliceCount - 1)] is { } shared
        && !SameSlice(Slice, shared);
    public string UseAllLabel => Localizer.Te("radial.use_all", "Use the All action");

    private static bool SameSlice(RadialSlice a, RadialSlice b)
    {
        var x = a.Clone(); x.PerApp = null;
        var y = b.Clone(); y.PerApp = null;
        return RadialMenuJson.Serialize(new RadialMenuDef { Slices = new List<RadialSlice> { x } })
            == RadialMenuJson.Serialize(new RadialMenuDef { Slices = new List<RadialSlice> { y } });
    }

    /// <summary>V33 #305: this application's slice goes back to the shared one.</summary>
    [RelayCommand]
    private void UseAll()
    {
        if (_full == null || _path.Count > 0) return;
        var shared = _full.Slices[SelectedSlice].Clone(); shared.PerApp = null;
        _top.Slices[SelectedSlice] = shared;
        LoadSlice();
        Refresh();
    }
    public string ActionsButtonText => Actions == null ? "" : Localizer.Te("tablet.ring.actions_button", "{app} actions…").Replace("{app}", Actions.App);

    /// <summary>V33 #305: the slice does <paramref name="a"/>: its keystroke, and its name (as an ExpressKey's label takes the action's name).</summary>
    public Task ChooseActionAsync(AppAction a)
    {
        var s = Slice;
        s.Action = RadialActions.Keys;
        s.Keys = AuxKeyBinding.FormatKeys(a.Combo);
        s.Label = a.Name;
        AppLog.Info($"Radial menu: slice {SelectedSlice + 1} set to {Actions?.App} action {a.Name}.");
        LoadSlice();
        Refresh();
        return Task.CompletedTask;
    }

    public RadialMenuEditorViewModel(string? menuJson, string title, AppActionList? actions = null)
    {
        _top = string.IsNullOrWhiteSpace(menuJson) ? RadialMenuDefaults.Create(Localizer.Te) : RadialMenuJson.Parse(menuJson);
        Actions = actions;
        AppKey = KeyFor(actions);
        if (AppKey != null)
        {
            // V33 #305: edit this application's menu; the one shared menu is kept to merge into on Save.
            _full = _top;
            _top = RadialMenuJson.ForApp(_full, AppKey);
        }
        Title = title;
        _size = _top.Size;
        _sizeInput = RadialMenuDef.StepForSize(_size).ToString(System.Globalization.CultureInfo.InvariantCulture);
        _transparency = _top.Transparency;
        _transparencyInput = _transparency.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _selectedSlice = 0;
        LoadSlice();
        Refresh();
    }

    // ── Texts (8 languages) ───────────────────────────────────────────────────
    public string Heading => Localizer.Te("radial.title", "Radial menu");
    public string HelpText => Localizer.Te("radial.editor_help",
        "Click a slice to choose what it does. Slices you leave empty close the menu when tapped.");
    public string SliceCaption => Actions == null
        ? Localizer.Tf("radial.slice", ("n", SelectedSlice + 1))
        : Localizer.Tf("radial.slice", ("n", SelectedSlice + 1)) + " · " + Actions.App;   // V33 #305: "Slice 1 · Logic Pro"
    public string LabelCaption => Localizer.Te("radial.label", "Name");
    public string ActionCaption => Localizer.Te("radial.action", "What it does");
    public IReadOnlyList<string> ActionNames { get; } = new[]
    {
        Localizer.Te("radial.action.none", "Nothing"),
        Localizer.Te("radial.action.keys", "Keystroke"),
        Localizer.Te("radial.action.click", "Mouse click"),
        Localizer.Te("radial.action.submenu", "Submenu (8 more slices)"),
        Localizer.Te("radial.action.open", "Open an app"),
        Localizer.Te("radial.action.keyboard", "Show or hide the keyboard"),   // V29 #141
    };
    public IReadOnlyList<string> ClickNames { get; } = new[]
    {
        Localizer.Te("binding.mouse.left", "Left click"),
        Localizer.Te("binding.mouse.right", "Right click"),
        Localizer.Te("binding.mouse.middle", "Middle click"),
        Localizer.Te("binding.mouse.double_click", "Double click"),
    };
    public string SetKeysLabel => Localizer.Te("radial.set_keys", "Set keystroke…");
    public string ChooseAppLabel => Localizer.Te("radial.choose_app", "Choose app…");
    public string EditSubmenuLabel => Localizer.Te("radial.edit_submenu", "Edit submenu");
    public string BackLabel => Localizer.Te("radial.back", "Back to the menu above");
    public string ClearSliceLabel => Localizer.Te("radial.clear_slice", "Clear slice");
    public string ResetLabel => Localizer.Te("radial.reset", "Reset menu");
    public string SizeCaption => Localizer.Te("radial.size", "Menu size");
    public string SizeSmall => Localizer.Te("radial.size_small", "Small");
    public string SizeLarge => Localizer.Te("radial.size_large", "Large");
    public string TransparencyCaption => Localizer.Te("radial.transparency", "Menu transparency");
    public string TransparencySolid => Localizer.Te("radial.transparency_solid", "Solid");
    public string TransparencyClear => Localizer.Te("radial.transparency_clear", "Clear");
    public string SaveLabel => Localizer.Te("save.button", "Save");
    public string CancelLabel => Localizer.Te("app.cancel", "Cancel");

    /// <summary>Short line under the picture (editor and Pen page) that explains a centre button just clicked.
    /// Empty until one of the four inner icons is clicked.</summary>
    [ObservableProperty] private string _centreHint = "";
    public bool HasCentreHint => !string.IsNullOrEmpty(CentreHint);
    partial void OnCentreHintChanged(string value) => OnPropertyChanged(nameof(HasCentreHint));

    /// <summary>What the four centre buttons do in the real on-screen menu, taken from the driver
    /// (<see cref="OpenTabletArtist.Dynamics"/> RadialMenu.CentreQuarterLocked) and the overlay (drag, Yes / No).</summary>
    public static string CentreHintFor(int code) => code switch
    {
        RadialMenuGeometry.Centre => Localizer.Te("radial.centre.close", "Closes the menu."),
        RadialMenuGeometry.Edit => Localizer.Te("radial.centre.edit", "Turns on edit mode: then tap a slice to choose what it does."),
        RadialMenuGeometry.Restore => Localizer.Te("radial.centre.restore", "Asks whether to restore the 8 default slices."),
        RadialMenuGeometry.Hand => Localizer.Te("radial.centre.hand", "Drag to move the menu."),
        _ => "",
    };

    /// <summary>The icon's name in the Info log (English, like other radial log lines).</summary>
    public static string CentreHintLogName(int code) => code switch
    {
        RadialMenuGeometry.Centre => "X",
        RadialMenuGeometry.Edit => "pencil",
        RadialMenuGeometry.Restore => "circular arrow",
        RadialMenuGeometry.Hand => "hand",
        _ => "centre button",
    };

    /// <summary>Show what this centre button does under the picture, and log it. Does not change any slice.</summary>
    public void ExplainCentre(int code)
    {
        var text = CentreHintFor(code);
        if (string.IsNullOrEmpty(text)) return;
        CentreHint = text;
        AppLog.Info($"Radial menu: the {CentreHintLogName(code)} in the picture was clicked: {text}");
    }

    // ── The ring on screen ────────────────────────────────────────────────────
    [ObservableProperty] private IReadOnlyList<string> _labels = Array.Empty<string>();
    [ObservableProperty] private IReadOnlyList<bool> _setFlags = Array.Empty<bool>();
    [ObservableProperty] private IReadOnlyList<bool> _submenuFlags = Array.Empty<bool>();
    [ObservableProperty] private string _where = "";
    [ObservableProperty] private bool _inSubmenu;

    // ── The selected slice ────────────────────────────────────────────────────
    [ObservableProperty] private int _selectedSlice;
    [ObservableProperty] private string _sliceLabel = "";
    [ObservableProperty] private int _actionIndex;
    [ObservableProperty] private int _clickIndex;
    [ObservableProperty] private string _keysText = "";
    [ObservableProperty] private string _appText = "";
    [ObservableProperty] private int _size;
    [ObservableProperty] private int _transparency;

    public bool IsKeys => ActionIndex == ActKeys;
    public bool IsClick => ActionIndex == ActClick;
    public bool IsSubmenu => ActionIndex == ActSubmenu;
    public bool IsOpen => ActionIndex == ActOpen;
    /// <summary>V29 #177 (Digital Groceries 20 Nov "Do it"; Grok 18:54: the slice list should point to the Keyboard tab): a keyboard slice
    /// says where the keyboard's own settings are.</summary>
    public bool IsKeyboard => ActionIndex == ActKeyboard;
    public string KeyboardTabNote => Localizer.Te("radial.keyboard_tab_note",
        "The keyboard's size, transparency and \"Holding pen button 1\" choice are on the Keyboard tab of the Pen page.");
    /// <summary>Submenus stop at <see cref="RadialMenuDef.MaxDepth"/> levels.</summary>
    public bool CanAddSubmenu => _path.Count + 1 < RadialMenuDef.MaxDepth;

    private RadialMenuDef Level => RadialMenuJson.Level(_top, _path) ?? _top;
    private RadialSlice Slice => Level.Slices[Math.Clamp(SelectedSlice, 0, RadialMenuDef.SliceCount - 1)];

    /// <summary>The menu as it stands now (tests).</summary>
    public RadialMenuDef Menu => RadialMenuJson.Normalize(_top);

    /// <summary>Open on a given slice of a given ring (the radial menu's pencil: edit the slice just tapped).</summary>
    public void GoTo(IReadOnlyList<int> path, int slice)
    {
        foreach (var i in path)
        {
            SelectSlice(i);
            if (Slice.Action != RadialActions.Submenu) break;
            EditSubmenu();
        }
        SelectSlice(slice);
    }

    public void SelectSlice(int i)
    {
        if (i < 0 || i >= RadialMenuDef.SliceCount) return;
        SelectedSlice = i;
    }

    partial void OnSelectedSliceChanged(int value) => LoadSlice();

    private void LoadSlice()
    {
        _loading = true;
        var s = Slice;
        SliceLabel = s.Label;
        ActionIndex = Math.Max(0, Array.IndexOf(ActionCodes, s.Action));
        ClickIndex = Math.Max(0, Array.IndexOf(ClickValues, s.Click ?? "Left"));
        KeysText = DescribeKeys(s.Keys);
        AppText = s.App ?? "";
        _loading = false;
        OnPropertyChanged(nameof(SliceCaption));
        NotifyActionFlags();
    }

    partial void OnSliceLabelChanged(string value)
    {
        if (_loading) return;
        Slice.Label = value ?? "";
        Refresh();
    }

    partial void OnActionIndexChanged(int value)
    {
        NotifyActionFlags();
        if (_loading) return;
        var s = Slice;
        var action = ActionCodes[Math.Clamp(value, 0, ActionCodes.Length - 1)];
        if (action == RadialActions.Submenu && !CanAddSubmenu) { ActionIndex = Array.IndexOf(ActionCodes, s.Action); return; }
        s.Action = action;
        if (action == RadialActions.Click && string.IsNullOrEmpty(s.Click)) s.Click = ClickValues[Math.Max(0, ClickIndex)];
        if (action == RadialActions.Submenu && s.Submenu == null) s.Submenu = new RadialMenuDef();
        if (action == RadialActions.Keyboard && string.IsNullOrWhiteSpace(s.Label))
        {
            s.Label = Localizer.Te("keyboard.title", "Keyboard");
            SliceLabel = s.Label;
        }
        Refresh();
    }

    partial void OnClickIndexChanged(int value)
    {
        if (_loading || value < 0) return;
        Slice.Click = ClickValues[Math.Clamp(value, 0, ClickValues.Length - 1)];
        if (string.IsNullOrWhiteSpace(Slice.Label)) { Slice.Label = ClickNames[value]; SliceLabel = Slice.Label; }
        Refresh();
    }

    partial void OnAppTextChanged(string value)
    {
        if (_loading) return;
        Slice.App = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        Refresh();
    }

    partial void OnSizeChanged(int value)
    {
        _top.Size = Math.Clamp(value, RadialMenuDef.MinSize, RadialMenuDef.MaxSize);
        OnPropertyChanged(nameof(PreviewDiameter));
        OnPropertyChanged(nameof(SizeText));
        _sizeInput = RadialMenuDef.StepForSize(value).ToString(System.Globalization.CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(SizeInput));
        OnPropertyChanged(nameof(SizeStep));
        OpenTabletArtist.Services.RadialMenuOverlay.ShowLookLive(CurrentJson());   // v27: an open menu follows at once
    }

    /// <summary>V29 #142: the colour palette's size (1-50, shown as a step 1 to 10 like the menu's), set on the Eraser page.</summary>
    public int PaletteSize
    {
        get => _top.PaletteSize;
        set
        {
            int v = Math.Clamp(value, RadialMenuDef.MinSize, RadialMenuDef.MaxSize);
            if (v == _top.PaletteSize) return;
            _top.PaletteSize = v;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PaletteSizeStep));
            OnPropertyChanged(nameof(PaletteSizeInput));
            // V29 #155 (Digital Groceries 20 Nov): an open palette follows at once, as the radial menu does (v27).
            OpenTabletArtist.Services.RadialMenuOverlay.ShowLookLive(CurrentJson());
        }
    }

    public int PaletteSizeStep
    {
        get => RadialMenuDef.StepForSize(PaletteSize);
        set => PaletteSize = RadialMenuDef.SizeForStep(Math.Clamp(value, RadialMenuDef.MinSizeStep, RadialMenuDef.MaxSizeStep));
    }

    /// <summary>The palette size as typed in its box: a step 1 to 10.</summary>
    public string PaletteSizeInput
    {
        get => PaletteSizeStep.ToString(System.Globalization.CultureInfo.InvariantCulture);
        set
        {
            if (TryParseSize(value, out var v)) PaletteSize = v;
            OnPropertyChanged();
        }
    }

    /// <summary>V36 item 76 (Digital Groceries 24 Dec 2026: "Let them have the option to make it transparent too"): the colour palette's own transparency, 0 (solid, the default)
    /// to <see cref="RadialMenuDef.MaxTransparency"/>, on the same scale as the menu's. The Pen page's Transparency slider edits it while its
    /// switch shows the Colour palette.</summary>
    public int PaletteTransparency
    {
        get => _top.PaletteTransparency;
        set
        {
            int v = Math.Clamp(value, RadialMenuDef.MinTransparency, RadialMenuDef.MaxTransparency);
            if (v == _top.PaletteTransparency) return;
            _top.PaletteTransparency = v;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PaletteTransparencyInput));
            OnPropertyChanged(nameof(PaletteOpacity));
            OpenTabletArtist.Services.RadialMenuOverlay.ShowLookLive(CurrentJson());   // an open palette follows at once
        }
    }

    /// <summary>The palette transparency as typed in its box ("40", "40%", "40,5"); the box always ends up showing the real value.</summary>
    public string PaletteTransparencyInput
    {
        get => PaletteTransparency.ToString(System.Globalization.CultureInfo.InvariantCulture);
        set
        {
            if (TryParsePercent(value, out var v)) PaletteTransparency = v;
            OnPropertyChanged();
        }
    }

    /// <summary>How solid the palette picture on the Pen page is drawn, so it matches the palette you will get.</summary>
    public double PaletteOpacity => RadialMenuDef.OpacityFor(PaletteTransparency);

    /// <summary>The menu the palette picture on the Eraser page draws its colours from (the user's own ones included).</summary>
    public RadialMenuDef PaletteMenu => _top;

    public string PaletteHeading => Localizer.Te("palette.title", "Colour Palette Settings");
    public string PaletteHelp => Localizer.Te("palette.help",
        "Press the pen button that opens the radial menu twice quickly to show this palette (twice again swaps back). Tap a colour: Photoshop takes it as the brush colour; in other apps it is copied, or pick it with the app's own eyedropper.");
    public string PaletteSizeCaption => Localizer.Te("palette.size", "Palette size");
    public string PaletteSolidNote => Localizer.Te("palette.solid", "The palette is always solid, so the colours you pick are exact.");

    /// <summary>v27 test (Digital Groceries 16:07): the size as the user sees and sets it, 1 to 10 (the sliders and the number box use this).
    /// <see cref="Size"/> stays the saved 1-50 the driver uses.</summary>
    public int SizeStep
    {
        get => RadialMenuDef.StepForSize(Size);
        set
        {
            int step = Math.Clamp(value, RadialMenuDef.MinSizeStep, RadialMenuDef.MaxSizeStep);
            if (step == SizeStep) return;
            Size = RadialMenuDef.SizeForStep(step);
        }
    }

    private string _sizeInput = "";

    /// <summary>The size as typed in the number box beside the slider (v27, Digital Groceries: the size was a read-only number), as a step
    /// 1 to 10 (Digital Groceries 16:07). Whatever is committed (Enter or leaving the box) is read as a number, clamped to 1-10 and applied,
    /// so the slider and the live preview follow; text that is not a number, or an empty box, puts the old value back.
    /// The box always ends up showing the real step.</summary>
    public string SizeInput
    {
        get => _sizeInput;
        set
        {
            if (TryParseSize(value, out var v)) Size = v;
            _sizeInput = SizeStep.ToString(System.Globalization.CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(SizeInput));
            OpenTabletArtist.Services.AppLog.Info($"Radial menu settings: menu size {_sizeInput} was entered in the number box.");
        }
    }

    /// <summary>Reads a typed menu size step (1-10): comma or dot, rounded and clamped to 1-10, and gives the saved size
    /// (1-50) for it.</summary>
    public static bool TryParseSize(string? text, out int size)
    {
        size = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim().Replace(',', '.');
        if (!double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)
            || double.IsNaN(d) || double.IsInfinity(d)) return false;
        int step = (int)Math.Round(Math.Clamp(d, RadialMenuDef.MinSizeStep, RadialMenuDef.MaxSizeStep), MidpointRounding.AwayFromZero);
        size = RadialMenuDef.SizeForStep(step);
        return true;
    }

    partial void OnTransparencyChanged(int value)
    {
        // v27: the value itself never goes past the limits (a slider or a typed value can't, a program might).
        int clamped = Math.Clamp(value, RadialMenuDef.MinTransparency, RadialMenuDef.MaxTransparency);
        if (clamped != value) { Transparency = clamped; return; }
        _top.Transparency = Math.Clamp(value, RadialMenuDef.MinTransparency, RadialMenuDef.MaxTransparency);
        OnPropertyChanged(nameof(TransparencyText));
        _transparencyInput = Math.Clamp(value, RadialMenuDef.MinTransparency, RadialMenuDef.MaxTransparency)
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(TransparencyInput));
        OpenTabletArtist.Services.RadialMenuOverlay.ShowLookLive(CurrentJson());   // v27: an open menu follows at once
    }

    private string _transparencyInput = "";

    /// <summary>The transparency as typed in the number box beside the slider (TASKS #59, Digital Groceries 18:21: also editable from the
    /// keyboard). Whatever is committed (Enter or leaving the box) is read as a number, "40", "40%" or "40,5", clamped to
    /// 0-100 and applied, so the slider and the live preview follow; text that is not a number puts the old value back.
    /// The box always ends up showing the real value.</summary>
    public string TransparencyInput
    {
        get => _transparencyInput;
        set
        {
            if (TryParsePercent(value, out var v)) Transparency = v;
            // Show the real value even when nothing changed (clamped, "abc", "40%").
            _transparencyInput = Math.Clamp(Transparency, RadialMenuDef.MinTransparency, RadialMenuDef.MaxTransparency)
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(TransparencyInput));
        }
    }

    /// <summary>Reads a typed percent: optional % sign, comma or dot, rounded and clamped to the transparency range.</summary>
    public static bool TryParsePercent(string? text, out int percent)
    {
        percent = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim().TrimEnd('%').Trim().Replace(',', '.');
        if (!double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)
            || double.IsNaN(d) || double.IsInfinity(d)) return false;
        percent = (int)Math.Round(Math.Clamp(d, RadialMenuDef.MinTransparency, RadialMenuDef.MaxTransparency), MidpointRounding.AwayFromZero);
        return true;
    }

    /// <summary>The transparency shown as a number next to its slider, "70%".</summary>
    public string TransparencyText => Math.Clamp(Transparency, RadialMenuDef.MinTransparency, RadialMenuDef.MaxTransparency)
        .ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";

    /// <summary>The size shown as a number next to the slider (1-50).</summary>
    public string SizeText => SizeStep.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Width and height in points of the live preview ring: the same size the menu has on screen
    /// (50 gives 320, 1 gives 180, 100 gives 460), so the slider shows what you will get.</summary>
    public double PreviewDiameter => 2 * RadialMenuGeometry.OuterRadius(Size);

    private void NotifyActionFlags()
    {
        OnPropertyChanged(nameof(IsKeys));
        OnPropertyChanged(nameof(IsClick));
        OnPropertyChanged(nameof(IsSubmenu));
        OnPropertyChanged(nameof(IsOpen));
        OnPropertyChanged(nameof(IsKeyboard));
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(IsOwnSlice));   // V33 #305
        var level = Level;
        Labels = level.Slices.Select(s => s.Label).ToList();
        SetFlags = level.Slices.Select(s => s.IsSet).ToList();
        SubmenuFlags = level.Slices.Select(s => s.Action == RadialActions.Submenu).ToList();
        InSubmenu = _path.Count > 0;
        var names = new List<string> { Localizer.Te("radial.top", "Top menu") };
        var cur = _top;
        foreach (var i in _path)
        {
            var name = cur.Slices[i].Label;
            names.Add(string.IsNullOrWhiteSpace(name) ? Localizer.Tf("radial.slice", ("n", i + 1)) : name);
            cur = cur.Slices[i].Submenu ?? cur;
        }
        Where = string.Join(" › ", names);
        OnPropertyChanged(nameof(CanAddSubmenu));
    }

    private static string DescribeKeys(string? keys)
    {
        if (string.IsNullOrWhiteSpace(keys)) return Localizer.Te("radial.no_keys", "No keystroke yet");
        var combo = AuxKeyBinding.ParseKeys(keys);
        return combo is { IsBound: true }
            ? AuxKeyBinding.Describe(new AuxBinding(AuxKind.Keyboard, combo, AuxKeyBinding.None, AuxKeyBinding.None))
            : keys;
    }

    [RelayCommand]
    private async Task SetKeys()
    {
        if (PickKeystroke == null) return;
        var s = Slice;
        var combo = AuxKeyBinding.ParseKeys(s.Keys) ?? AuxCombo.Unbound;
        var initial = combo.IsBound
            ? new AuxBinding(AuxKind.Keyboard, combo, AuxKeyBinding.None, AuxKeyBinding.None)
            : AuxBinding.Unbound;
        AuxBinding? result;
        using (BindingEditorContext.KeysOnlyScope()) result = await PickKeystroke(initial);
        if (result is not { } b) return;
        if (b.Kind == AuxKind.Keyboard && b.Combo.IsBound)
        {
            s.Action = RadialActions.Keys;
            s.Keys = AuxKeyBinding.FormatKeys(b.Combo);
            if (string.IsNullOrWhiteSpace(s.Label)) s.Label = AuxKeyBinding.Describe(b);
        }
        else if (b.Kind == AuxKind.Mouse && !string.IsNullOrEmpty(b.MouseButton) && Array.IndexOf(ClickValues, b.MouseButton) >= 0)
        {
            s.Action = RadialActions.Click;
            s.Click = b.MouseButton;
            if (string.IsNullOrWhiteSpace(s.Label)) s.Label = AuxKeyBinding.Describe(b);
        }
        else if (!b.IsBound)
        {
            s.Keys = null;
        }
        LoadSlice();
        Refresh();
    }

    [RelayCommand]
    private async Task ChooseApp()
    {
        if (PickApp == null) return;
        var path = await PickApp();
        if (string.IsNullOrWhiteSpace(path)) return;
        var s = Slice;
        s.Action = RadialActions.Open;
        s.App = path;
        if (string.IsNullOrWhiteSpace(s.Label))
            s.Label = System.IO.Path.GetFileNameWithoutExtension(path.TrimEnd('/'));
        LoadSlice();
        Refresh();
    }

    [RelayCommand]
    private void EditSubmenu()
    {
        var s = Slice;
        if (s.Action != RadialActions.Submenu || !CanAddSubmenu) return;
        s.Submenu ??= new RadialMenuDef();
        s.Submenu = RadialMenuJson.Normalize(s.Submenu);
        _path.Add(SelectedSlice);
        SelectedSlice = 0;
        LoadSlice();
        Refresh();
    }

    [RelayCommand]
    private void Back()
    {
        if (_path.Count == 0) return;
        var from = _path[^1];
        _path.RemoveAt(_path.Count - 1);
        SelectedSlice = from;
        LoadSlice();
        Refresh();
    }

    [RelayCommand]
    private void ClearSlice()
    {
        var level = Level;
        // V33 #305: clearing the shared slice keeps what it does in particular applications.
        level.Slices[SelectedSlice] = new RadialSlice { PerApp = level.Slices[SelectedSlice].PerApp };
        LoadSlice();
        Refresh();
    }

    [RelayCommand]
    private void Reset()
    {
        // V33 #305: for an application, "Reset menu" gives it the shared slices again; for All, the factory menu.
        _top = _full != null ? RadialMenuJson.ForApp(_full, null) : RadialMenuDefaults.Create(Localizer.Te);
        _path.Clear();
        Size = _top.Size;
        Transparency = _top.Transparency;
        SelectedSlice = 0;
        LoadSlice();
        Refresh();
    }

    /// <summary>The menu as it is now (JSON), with the size and transparency the sliders show. TASKS #63: the Pen page's sliders use it.</summary>
    public string CurrentJson()
    {
        _top.Size = Math.Clamp(Size, RadialMenuDef.MinSize, RadialMenuDef.MaxSize);
        _top.Transparency = Math.Clamp(Transparency, RadialMenuDef.MinTransparency, RadialMenuDef.MaxTransparency);
        return Whole();
    }

    /// <summary>The menu to keep: for an application, the shared menu with this application's slices merged in (V33 #305).</summary>
    private string Whole() =>
        RadialMenuJson.Serialize(_full != null && AppKey != null ? RadialMenuJson.MergeForApp(_full, AppKey, _top) : _top);

    [RelayCommand]
    private void Save()
    {
        _top.Size = Size;
        _top.Transparency = Transparency;
        Result = Whole();
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        CloseRequested?.Invoke();
    }
}
