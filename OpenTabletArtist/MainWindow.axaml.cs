using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Helpers;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OtdInterop;

namespace OpenTabletArtist;

public partial class MainWindow : Window
{
    private bool _allowClose;
    // One-time "still running in the tray" hint, persisted so it only shows on the first close (#72).
    // Skipped for --background sign-in launches (#381).
    private bool _trayHintShown = Program.LaunchInBackground || AppSettings.Get("TrayHintShown") == "true";
    private ProfileSwitchService? _switchSub;  // tracked so we can unsubscribe on DataContext change / close
    private MonitorCycleService? _cycleSub;    // ditto, for the monitor-cycle toast (#89)

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnSettingsUndoKey, RoutingStrategies.Tunnel);
        // Title stays the bare app name so the taskbar / Alt-Tab entry reads "OpenTabletArtist" (it also
        // shows small in the extended-chrome caption top-left); the version lives on Home's About card.
        Title = "Tablet App for Mac";
        // DataContext is set in XAML (<vm:MainViewModel/>), so it's already assigned here and the
        // DataContextChanged from that assignment fired inside InitializeComponent, before we could
        // handle it. Wire the switch subscription now for the current VM, and keep the handler for
        // any later DataContext change. (#320)
        OnDataContextChanged(this, EventArgs.Empty);
        DataContextChanged += OnDataContextChanged;
        // V33 #307 (Digital Groceries 3 Dec 2026: "import settings file if the settings app is dragged and dropped anywhere over the app"):
        // a file dropped anywhere on the window is imported as Import… does; anything else gets a line saying it isn't a settings file.
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnFileDragOver);
        AddHandler(DragDrop.DropEvent, OnFileDrop);
        // Version 29: the Setting search box follows the tabs' width (window size, language).
        NavTabs.SizeChanged += (_, _) => FitSearchToTabs();
        // Regaining focus re-pulls settings so an external edit (e.g. the mapping changed in the OTD UX
        // while we were in the background) is picked up promptly rather than on the next fallback poll.
        Activated += (_, _) => (DataContext as MainViewModel)?.OnWindowActivated();
        // Version 25: a monitor plugged in, unplugged or rearranged re-fits a remembered All displays mapping
        // (and saves it) even when the Tablet page isn't open.
        Screens.Changed += OnScreensChanged;
        // Version 7 test 7: log every time the window opens, and hide it again if something opened it during a
        // login start without a request (the stack says what did).
        Opened += (_, _) =>
        {
            if (_showRequested || !Program.LaunchInBackground) { AppLog.Info($"Window: opened (requested {_showRequested}, login start {Program.LaunchInBackground})."); return; }
            var who = string.Join(" < ", Environment.StackTrace.Split('\n').Skip(2).Take(6).Select(l => l.Trim()));
            AppLog.Info("Window: opened without a request during a login start: " + who);
            if (DateTime.UtcNow < HiddenStartUntil) { HideToTray("login start reopen"); }
        };
        Closed += (_, _) =>
        {
            if (_switchSub != null) { _switchSub.Switched -= OnProfileSwitched; _switchSub.SwitchFailed -= OnProfileSwitchFailed; _switchSub.RestoreFailed -= OnProfileRestoreFailed; }
            if (_cycleSub != null) _cycleSub.Cycled -= OnMonitorCycled;
            WireSearch(null);
            Screens.Changed -= OnScreensChanged;
            ProfileToast.Dismiss();
            (DataContext as MainViewModel)?.Dispose();
        };
    }

    // Report manual preset and monitor hotkey actions even while the app is in the tray.
    // Digital Groceries 18 Dec 2026: Command+Z and Command+Shift+Z undo and redo a settings change. A text box keeps its own undo.
    private void OnSettingsUndoKey(object? sender, KeyEventArgs e)
    {
        if (e.Source is TextBox) return;
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Meta) || e.Key != Key.Z) return;
        if (DataContext is not MainViewModel vm) return;
        e.Handled = true;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) _ = vm.RedoSettingsCommand.ExecuteAsync(null);
        else _ = vm.UndoSettingsCommand.ExecuteAsync(null);
    }

    private void OnScreensChanged(object? sender, EventArgs e) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() => (DataContext as MainViewModel)?.RefitAllDisplaysQuietly());

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_switchSub != null) { _switchSub.Switched -= OnProfileSwitched; _switchSub.SwitchFailed -= OnProfileSwitchFailed; _switchSub.RestoreFailed -= OnProfileRestoreFailed; }
        if (_cycleSub != null) _cycleSub.Cycled -= OnMonitorCycled;

        var vm = DataContext as MainViewModel;
        _switchSub = vm?.ProfileSwitch;
        _cycleSub = vm?.MonitorCycle;
        if (_switchSub != null) { _switchSub.Switched += OnProfileSwitched; _switchSub.SwitchFailed += OnProfileSwitchFailed; _switchSub.RestoreFailed += OnProfileRestoreFailed; }
        if (_cycleSub != null) _cycleSub.Cycled += OnMonitorCycled;
        WireSearch(vm);
    }

    private void OnProfileSwitched(string? snapshot)
    {
        // The Switched continuation may resume off the UI thread; marshal before touching windows.
        Dispatcher.UIThread.Post(() => ProfileToast.Show(
            snapshot == null ? "Restored saved settings" : $"Switched to “{snapshot}”"));
    }

    // A hotkey whose preset has gone (deleted or moved outside the app, or while OTA was closed) used to
    // do nothing at all, which is indistinguishable from the hotkey being broken. Same toast channel as a
    // successful switch — the press happened over another app, so this is the only place it can be said.
    // The mapping is deliberately left alone: TryLoad fails for an unreadable preset as well as an absent
    // one, and DeletePreset already takes the same care not to drop a hotkey whose file is still there.
    private void OnProfileSwitchFailed(string snapshot) =>
        Dispatcher.UIThread.Post(() => ProfileToast.Show($"Couldn't load preset “{snapshot}”"));

    // A restore that didn't happen. The override cue stays up (the override really is still active), so
    // this says why — the dangerous case is the artist believing they're back on their default while the
    // tablet is still running a preset (#734).
    private void OnProfileRestoreFailed(SettingsRestoreStatus status) =>
        Dispatcher.UIThread.Post(() => ProfileToast.Show(status switch
        {
            SettingsRestoreStatus.SourceUnavailable => "Couldn't restore: saved settings unreadable",
            SettingsRestoreStatus.Disconnected => "Couldn't restore: not connected",
            // The daemon changed under the restore, so the preset it would have ended belonged to the
            // daemon that has gone — saying "preset still active" about the new one would be wrong (#803).
            _ => "Couldn't restore your saved settings",
        }));

    private void OnMonitorCycled(string message) =>
        Dispatcher.UIThread.Post(() => ProfileToast.Show(message));

    /// <summary>Permit a real close — used by the tray's Quit. Without it, closing hides to the tray.</summary>
    public void AllowCloseForQuit() => _allowClose = true;

    // The client area is extended under the title bar (#titlebar), so the top strip is our own drag
    // handle: left-drag moves the window; double-click toggles maximize (standard title-bar behaviour).
    // V29 #164: when the Mac's drag doesn't start (pen presses, and about half the mouse presses on Digital Groceries' Mac), the app moves the
    // window itself (see Helpers.TitleBarDrag; Grok's review: no capture until the app takes over, moves heard on the whole window,
    // a stale press cleared, only a normal-size window).
    private readonly TitleBarDrag _titleDrag = new();
    private Point _grab;
    private bool _titleHandlersAdded;

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        EndTitleDrag(e.Pointer);   // a press whose release the Mac's own drag swallowed
        if (!_titleHandlersAdded)
        {
            AddHandler(PointerMovedEvent, OnTitleDragMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
            AddHandler(PointerReleasedEvent, (_, ev) => EndTitleDrag(ev.Pointer), RoutingStrategies.Tunnel, handledEventsToo: true);
            _titleHandlersAdded = true;
        }
        if (WindowState == WindowState.Normal)
        {
            _grab = e.GetPosition(this);
            _pressedAt = RealPosition();
            _titleDrag.Press(_pressedAt, DateTime.UtcNow);
            _moveNotes = 0; _lastPointer = null;
        }
        // V29 #176 build 12: on macOS 27.2 and later the Mac's own drag of a custom title bar is broken (fails or starts seconds late;
        // warpdotdev/warp#16508, Apple FB25207761); like the other affected apps, the window is moved by hand and macOS is never asked.
        if (ManualDragOs && WindowState == WindowState.Normal && MacDesktop.CursorLocation() is { } c)
        {
            if (!_madeNotMovable)
            {
                _madeNotMovable = true;
                AppLog.Info($"Window drag: macOS's own window dragging switched off for this window ({(MacWindowDrag.MakeNotMovableByMac(this) ? "done" : "not possible")}); the app moves it (#176).");
            }
            _titleDrag.Release();
            _manualDrag.Press(RealPosition(), new PixelPoint((int)Math.Round(c.X), (int)Math.Round(c.Y)));
            _manualNotes = 0;
            e.Pointer.Capture(this);
            return;
        }
        // V29 #176 (Grok's review): start the Mac's own drag with the press macOS is handling right now, as Finder's windows are
        // dragged; Avalonia's BeginMoveDrag uses the last press it recorded, which can be an older one.
        if (OperatingSystem.IsMacOS())
        {
            if (MacWindowDrag.TryStart(this, e.Timestamp, out var note))
            {
                // Build 10 (Digital Groceries 16:54: "Now it doesnt work half the time"): macOS took every request but moved the window only about half
                // the time, and the app's backup had been switched off for these presses. The backup stays on: it takes over when the real
                // window hasn't moved after a few pixels. A release the Mac's drag swallows is caught by the real button state on each move.
                AppLog.Info($"Window drag: the Mac's own drag was asked for with this press ({note}) (#176).");
                return;
            }
            AppLog.Info($"Window drag: this press couldn't start the Mac's own drag ({note}); asking Avalonia (#176).");
        }
        BeginMoveDrag(e);
    }

    /// <summary>V29 #176: where the window really is (the NSWindow's frame); Avalonia's Position follows the Mac's moves later.</summary>
    private PixelPoint RealPosition() => MacWindowDrag.TopLeft(this) ?? Position;

    private PixelSize FramePixels()
    {
        var fs = FrameSize ?? ClientSize;   // on macOS these are points, the same units as Position and the screens
        return new PixelSize((int)Math.Round(fs.Width), (int)Math.Round(fs.Height));
    }

    private System.Collections.Generic.List<TitleBarDrag.ScreenArea> ScreenAreas() =>
        Screens.All.Select(sc => new TitleBarDrag.ScreenArea(sc.Bounds, sc.WorkingArea)).ToList();

    // Grok's review: since macOS 26 a process can be shown a compatibility version (16.x), which would silently switch this off; the
    // hand-made drag works on every macOS version (Warp found it reliable), so it is used on all of them.
    private static readonly bool ManualDragOs = OperatingSystem.IsMacOS();
    private readonly ManualWindowDrag _manualDrag = new();
    private bool _madeNotMovable;
    private int _manualNotes;

    /// <summary>#176 build 12: one move of the hand-made drag (macOS 27.2+).</summary>
    private void ManualDragMoved(PointerEventArgs e)
    {
        if (MacWindowDrag.LeftButtonUp()) { EndManualDrag(e.Pointer, "macOS says the button is up"); return; }
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { EndManualDrag(e.Pointer, "the app saw the button up"); return; }
        if (MacDesktop.CursorLocation() is not { } c) return;
        bool wasMoving = _manualDrag.Moving;
        var real = RealPosition();
        if (_manualDrag.LastSet is { } last && (Math.Abs(real.X - last.X) > 2 || Math.Abs(real.Y - last.Y) > 2) && _manualNotes < 3)
        {
            _manualNotes++;   // the logs for the next report: does macOS put the window elsewhere than the app asked?
            AppLog.Info($"Window drag: the window is at {real.X},{real.Y}; the app put it at {last.X},{last.Y} (#176).");
        }
        if (_manualDrag.Move(new PixelPoint((int)Math.Round(c.X), (int)Math.Round(c.Y))) is not { } to) return;
        if (!wasMoving)
            AppLog.Info($"Window drag: the app moves the window itself ({e.Pointer.Type}, from {real.X},{real.Y}, scale {RenderScaling:0.##}; "
                        + $"macOS {Environment.OSVersion.Version}; the Mac's own drag of custom title bars is unreliable on 27.2) (#176).");
        Position = to;
    }

    private void EndManualDrag(IPointer? pointer, string why = "released")
    {
        if (!_manualDrag.Pressed) return;
        bool moved = _manualDrag.Release();
        pointer?.Capture(null);
        if (!moved) return;
        var real = RealPosition();
        AppLog.Info($"Window drag by the app ended at {real.X},{real.Y} (scale {RenderScaling:0.##}; {why}) (#176).");
        if (TitleBarDrag.BelowMenuBar(new PixelRect(real, FramePixels()), ScreenAreas()) is { } down)
        {
            AppLog.Info($"Window drag: its top was under the menu bar; moved down to {down.X},{down.Y} (#176).");
            Position = down;
        }
    }

    private PixelPoint _pressedAt;
    private int _moveNotes;
    private PixelPoint? _lastPointer;

    private void OnTitleDragMoved(object? sender, PointerEventArgs e)
    {
        if (_manualDrag.Pressed) { ManualDragMoved(e); return; }
        if (!_titleDrag.Pressed) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { EndTitleDrag(e.Pointer); return; }
        // #176 (Grok's review): Avalonia may still think the button is down when the Mac's drag swallowed the release; ask macOS.
        if (OperatingSystem.IsMacOS() && MacWindowDrag.LeftButtonUp())
        {
            AppLog.Info($"Window drag: macOS says the button is up while the app still had it pressed ({e.Pointer.Type}); the drag ends here (#176).");
            EndTitleDrag(e.Pointer);
            return;
        }
        bool wasByApp = _titleDrag.ByApp;
        var pointer = this.PointToScreen(e.GetPosition(this));
        _lastPointer = pointer;
        var fromGrab = pointer - this.PointToScreen(_grab);
        var real = RealPosition();
        if (wasByApp && real != Position && _moveNotes < 3)
        {
            _moveNotes++;   // #176 logs for build 10: where macOS really has the window against where the app put it
            AppLog.Info($"Window drag: the window is at {real.X},{real.Y}; the app last put it at {Position.X},{Position.Y}.");
        }
        int? workTop = OperatingSystem.IsMacOS() ? TitleBarDrag.WorkTopOf(new PixelRect(real, FramePixels()), ScreenAreas()) : null;
        var to = _titleDrag.Move(real, fromGrab, DateTime.UtcNow, workTop);
        if (!wasByApp && !_titleDrag.Pressed && to is null && real != _pressedAt)
            AppLog.Info($"Window drag: the Mac's own drag moved the window ({_pressedAt.X},{_pressedAt.Y} -> {real.X},{real.Y}) (#176).");
        if (wasByApp && !_titleDrag.Pressed)
        {
            AppLog.Info("Window drag: the Mac's own drag started late; the app stopped moving the window.");
            e.Pointer.Capture(null);
            return;
        }
        if (to is not { } target) return;
        if (!wasByApp)
        {
            AppLog.Info($"Window drag: the Mac's drag didn't start ({e.Pointer.Type}, window {real.X},{real.Y}, scale "
                        + $"{RenderScaling:0.##}); the app moves the window (#164).");
            e.Pointer.Capture(this);   // keep the moves while the window follows the pointer
        }
        Position = target;
    }

    private void OnTitleBarReleased(object? sender, PointerReleasedEventArgs e) => EndTitleDrag(e.Pointer);

    private void EndTitleDrag(IPointer? pointer)
    {
        EndManualDrag(pointer);
        bool byApp = _titleDrag.ByApp;
        if (_titleDrag.Release())
        {
            var real = RealPosition();
            AppLog.Info($"Window drag by the app ended at {real.X},{real.Y} (Position {Position.X},{Position.Y}, scale {RenderScaling:0.##}).");
            // #176 build 12: no snapping across screens any more (it made the window jump; Digital Groceries, build 11: "jittery").
        }
        if (byApp) pointer?.Capture(null);
    }

    private void OnTitleBarDoubleTapped(object? sender, TappedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ClampToWorkingArea();
        // Turn off Windows' pen/touch tap-feedback rings across the app — they're just visual noise on a
        // drawing-tablet UI. Per-window; gestures (e.g. right-click) still work.
        ShellPenFeedback.DisableFor(this);
    }

    /// <summary>
    /// Shrink + re-center the window when the default size doesn't fit the current screen's working
    /// area. A 1080p display at 150% scale is only 1280x720 logical — less than the default height
    /// once the taskbar and title bar are subtracted — so without this the top edge sits above the
    /// screen and the bottom hides under the taskbar (#274).
    /// </summary>
    private void ClampToWorkingArea()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;

        var scaling = screen.Scaling;
        var wa = screen.WorkingArea;        // physical pixels, excludes the taskbar
        var workW = wa.Width / scaling;     // logical (DIPs)
        var workH = wa.Height / scaling;

        // Headroom so the title bar and window edges stay comfortably reachable.
        var maxW = Math.Max(MinWidth, workW - 24);
        var maxH = Math.Max(MinHeight, workH - 48);

        var newW = Math.Min(Width, maxW);
        var newH = Math.Min(Height, maxH);
        if (newW >= Width && newH >= Height) return;   // already fits

        Width = newW;
        Height = newH;

        // Re-center within the working area (Position is in physical pixels).
        Position = new PixelPoint(
            wa.X + (int)((wa.Width - newW * scaling) / 2),
            wa.Y + (int)((wa.Height - newH * scaling) / 2));
    }

    /// <summary>Surface the window from a hidden/minimized state and focus it. Used by the tray click
    /// and by a second app instance asking the running one to come forward (#191).</summary>
    public void BringToFront() => BringToFront("app request");

    /// <summary>Version 7 test 7/8: until this time (UTC) a login start stays hidden: automatic requests to show the
    /// window (macOS reopen event, second-copy signal) are ignored and logged. Clicks in the pen menu still show it.</summary>
    public static DateTime HiddenStartUntil { get; set; } = DateTime.MinValue;
    private bool _showRequested;

    public static bool KeepHidden(bool byUser, bool background, DateTime now, DateTime until) =>
        KeepHidden(byUser, background, now, until, alreadyIgnored: 0);

    /// <summary>TASKS #79 (Version 28): only the FIRST automatic show request of a login start is ignored. At login
    /// macOS can send one by itself (the login item and "reopen windows" both start the app), but a person who opens
    /// the app again because nothing appeared sends more: Daniel (15 Nov) opened it 4 times in 31 s and saw nothing
    /// until the quiet minute ran out. From the second request on, the window shows.</summary>
    public static bool KeepHidden(bool byUser, bool background, DateTime now, DateTime until, int alreadyIgnored) =>
        !byUser && background && now < until && alreadyIgnored == 0;

    /// <summary>How many automatic show requests this login start has ignored so far (at most one, TASKS #79).</summary>
    private static int _ignoredLoginShows;

    public void BringToFront(string reason, bool byUser = true)
    {
        var now = DateTime.UtcNow;
        if (KeepHidden(byUser, Program.LaunchInBackground, now, HiddenStartUntil, _ignoredLoginShows))
        {
            _ignoredLoginShows++;
            AppLog.Info($"Window: kept hidden at login (ignored: {reason}). A second request in the first minute shows the window.");
            return;
        }
        if (!byUser && Program.LaunchInBackground && now < HiddenStartUntil)
            AppLog.Info($"Window: a second show request during the quiet login minute ({reason}): taken as the user's, showing the window.");
        AppLog.Info($"Window: shown ({reason}).");
        _showRequested = true;
        // Version 7 test 9: Dock icon back before the window appears.
        MacActivationPolicy.SetRegular();
        // Version 7 test 8: first user-visible show after a login start assigns MainWindow (it was left
        // unset so Avalonia would not auto-show it at startup).
        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
            && !ReferenceEquals(desktop.MainWindow, this))
            desktop.MainWindow = this;
        Show();
        WindowState = WindowState.Normal;
        Activate();
        // Quiet-login tablet VMs may have enumerated displays while MainWindow was unset (empty list).
        // Re-read after Show so Avalonia Screens has a platform handle (sync call can still be empty).
        Dispatcher.UIThread.Post(() => (DataContext as MainViewModel)?.RefreshTabletDisplays());
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose)
        {
            // Close minimizes to the tray instead of exiting; Quit is via the tray menu (#72).
            e.Cancel = true;
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                AppSettings.Set("TrayHintShown", "true");
                _ = ShowTrayHintThenHide();
            }
            else
            {
                HideToTray("window closed");
            }
        }
        base.OnClosing(e);
    }

    /// <summary>Version 7 test 9: hide to the pen menu and drop the Dock icon (Accessory).</summary>
    private void HideToTray(string reason)
    {
        Hide();
        MacActivationPolicy.SetAccessory();
        AppLog.Info($"Window: hidden to pen menu ({reason}).");
    }

    private async Task ShowTrayHintThenHide()
    {
        await Dialogs.ShowMessageAsync(
            "Still running in the tray",
            "Tablet App for Mac is still running in the system tray. Click the tray icon to reopen it, " +
            "or right-click it and choose Quit to exit.",
            this);
        HideToTray("tray hint closed");
    }

    // ── Developer screenshots (#437) ──────────────────────────────────────────────────────────────

    // Capture the whole window UI (backdrop + page menu + the current page), not just the content host —
    // rendering the content alone drops the backdrop and leaves cards floating on transparent.
    private Control? RootVisual => Content as Control;

    /// <summary>Version 22 BETA 3: a PNG of the whole window for "Report a problem or send a recommendation…",
    /// saved in a temporary folder. Null when the window has not been laid out yet or the picture fails.</summary>
    internal string? CaptureReportPicture()
    {
        try
        {
            if (RootVisual is not { } visual) return null;
            var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TabletApp-report");
            System.IO.Directory.CreateDirectory(dir);
            // A report that never finished (the app quit with the sheet open) leaves its picture behind: tidy old ones.
            foreach (var old in System.IO.Directory.EnumerateFiles(dir, "app-window-*.png"))
                try { if (System.IO.File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) System.IO.File.Delete(old); }
                catch (Exception) { /* next time */ }
            var name = $"app-window-{DateTime.Now:yyyyMMdd-HHmmss}";
            var path = System.IO.Path.Combine(dir, name + ".png");
            if (PageScreenshot.RenderTo(visual, RenderScaling, name, dir, ScreenshotFormat.PNG) == 0) return null;
            // An empty file (nothing drawn) is not worth sending.
            return System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length > 0 ? path : null;
        }
        catch (Exception ex) { AppLog.Warn("Report: couldn't take the picture of the app window.", ex); return null; }
    }

    // The nav-bar on-page capture control: render whatever page is currently shown.
    private void OnCapturePage(object? sender, RoutedEventArgs e)
    {
        var saved = RootVisual is { } v
            ? PageScreenshot.Render(v, RenderScaling, "page", DeveloperSettings.Instance.ScreenshotFormat)
            : 0;
        _ = FlashCaptureButton(saved > 0);
    }

    // Briefly confirm the capture on the button itself (no room for a status line in the nav).
    private async Task FlashCaptureButton(bool ok)
    {
        var original = CapturePageButton.Content;
        CapturePageButton.Content = FlashContent(ok);
        await Task.Delay(1100);
        CapturePageButton.Content = original;
    }

    // Icon + label ("Saved"/"Failed") built in code, since the content is swapped transiently (#551).
    private static Control FlashContent(bool ok)
    {
        var brushKey = ok ? "TextPrimaryBrush" : "ErrorBrush"; // #593: success is the check icon, not green
        var brush = Application.Current?.TryFindResource(brushKey, out var b) == true && b is IBrush ib
            ? ib : Brushes.Gray;
        var geo = Application.Current?.TryFindResource(ok ? "IconCheckCircle" : "IconAlertCircle",
            out var g) == true ? g as Geometry : null;
        return new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new PathIcon { Data = geo, Width = 13, Height = 13, Foreground = brush,
                               VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center },
                new TextBlock { Text = ok ? "Saved" : "Failed", Foreground = brush,
                                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center },
            },
        };
    }

    /// <summary>Navigate every page in turn (Home, root nav leaves, each ADVANCED sub-tab), saving a
    /// screenshot of each into one fresh timestamped sub-folder, then restore the original page. Returns
    /// how many were saved and the folder they went to. Driven from the Developer tab's "Screenshot all
    /// pages" button (which owns the visual + the shell it navigates).</summary>
    public async Task<(int Count, string Directory)> CaptureAllPagesAsync()
    {
        if (DataContext is not MainViewModel vm || RootVisual is not { } visual)
            return (0, PageScreenshot.Directory());
        double scale = RenderScaling;
        var format = DeveloperSettings.Instance.ScreenshotFormat;
        var dir = PageScreenshot.CreateSweepDirectory();
        var originalPage = vm.CurrentPage;
        var originalTab = vm.Advanced.SelectedTab;
        // Settings' tab was not restored, so a sweep started from Theme ended on Dev (#690).
        var originalSettingsTab = vm.Settings.SelectedTab;
        int saved = 0;
        try
        {
            foreach (var (slug, navigate) in vm.ScreenshotTargets())
            {
                navigate();
                await Task.Delay(240); // let the page bind + lay out + a frame compose before rendering

                // Whatever is on screen may divide again — the tablet and pen pages' tab menus, and the
                // Theme and Dev subtab rails. Capture each, then put the selected one back. Found through
                // ITabbedContent in the visual tree rather than by testing the page VM's type: the old
                // check was "CurrentPage is TabletPageViewModel, then find a TabletDetailView", which the
                // Pen page passed and then failed — PenPageViewModel derives from TabletPageViewModel but
                // the view is PenDetailView — so Pen quietly got one shot of whichever tab was open (#690).
                if (this.GetVisualDescendants().OfType<ITabbedContent>().FirstOrDefault() is { } tabbed)
                {
                    var tabs = tabbed.VisibleTabButtons();
                    var selected = tabs.FirstOrDefault(t => t.IsChecked == true);
                    foreach (var tab in tabs)
                    {
                        tab.IsChecked = true;
                        await Task.Delay(200);
                        if (PageScreenshot.RenderTo(visual, scale, $"{slug}-{TabSlug(tab)}", dir, format) > 0) saved++;
                    }
                    if (selected != null) selected.IsChecked = true;
                    continue;
                }

                if (PageScreenshot.RenderTo(visual, scale, slug, dir, format) > 0) saved++;
            }
        }
        finally
        {
            vm.Advanced.SelectedTab = originalTab;
            vm.Settings.SelectedTab = originalSettingsTab;
            vm.CurrentPage = originalPage;
        }
        return (saved, dir);
    }

    private static string TabSlug(RadioButton tab) =>
        (tab.Content?.ToString() ?? "tab").ToLowerInvariant().Replace(' ', '-');

    /// <summary>V33 #307: the local path of the first file being dragged, or null when it carries no file.</summary>
    internal static string? DroppedFile(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).FirstOrDefault(p => !string.IsNullOrEmpty(p));

    private void OnFileDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DroppedFile(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnFileDrop(object? sender, DragEventArgs e)
    {
        if (DroppedFile(e) is not { } path || DataContext is not MainViewModel vm) return;
        e.Handled = true;
        AppLog.Info($"A file was dropped on the window: {System.IO.Path.GetFileName(path)}.");
        vm.DropFile(path);
    }

    /// <summary>V36: the Tablet page's Options… (moved up next to Advanced, Digital Groceries 22 Dec 2026).</summary>
    private void OnNavOptions(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        foreach (var v in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this))
            if (v is Views.TabletDetailView t && t.IsEffectivelyVisible) { t.OpenOptions(); return; }
    }


}
