using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace OpenTabletArtist.Services;

/// <summary>
/// Wacom-like on-screen display for Touch Ring modes. The ring plugin (running inside the daemon) writes
/// the new mode to a small file each time the ring button is pressed; this watches that file and shows the
/// mode's name and position ("● ○ ○") for a moment, without taking focus from the drawing app.
/// Off when the "RingModeHud" app setting is "0".
/// </summary>
public sealed class RingModeHud : IDisposable
{
    public const string SettingKey = "RingModeHud";

    /// <summary>Same place the plugin writes (RingModeState.StateFilePath): the per-user temp folder,
    /// which the daemon inherits from the app that starts it.</summary>
    public static string StateFilePath { get; } =
        Path.Combine(Path.GetTempPath(), "OpenTabletArtist", "ring-mode");

    public static bool Enabled
    {
        get => AppSettings.Get(SettingKey) != "0";
        set => AppSettings.Set(SettingKey, value ? "1" : "0");
    }

    private FileSystemWatcher? _watcher;
    private Window? _window;
    private TextBlock? _name;
    private TextBlock? _dots;
    private TextBlock? _header;
    private DispatcherTimer? _hideTimer;
    private string _lastContent = "";

    public void Start()
    {
        try
        {
            var dir = Path.GetDirectoryName(StateFilePath)!;
            Directory.CreateDirectory(dir);
            _watcher = new FileSystemWatcher(dir, Path.GetFileName(StateFilePath))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            _watcher.Changed += (_, _) => OnFileChanged();
            _watcher.Created += (_, _) => OnFileChanged();
            _watcher.Renamed += (_, _) => OnFileChanged();
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception e)
        {
            AppLog.Warn("Ring mode display unavailable", e);
        }
    }

    private void OnFileChanged()
    {
        string content;
        try { content = File.ReadAllText(StateFilePath); }
        catch (IOException) { return; }          // mid-rename; the next event has it
        catch (UnauthorizedAccessException) { return; }
        if (!TryParse(content, out var mode, out var count, out var name)) return;
        // Watcher events arrive on thread-pool threads; the de-dupe reads the UI-thread timer and shared
        // state, so do it on the UI thread (build G; flagged in the E review).
        Dispatcher.UIThread.Post(() =>
        {
            // Every press writes the file, so the same mode twice in a row is still a press (wrap with one
            // mode) — but a watcher can fire twice for one write, so ignore exact repeats within the timer.
            if (content == _lastContent && _hideTimer?.IsEnabled == true) return;
            _lastContent = content;
            if (!Enabled) return;
            Show(mode, count, name);
        });
    }

    /// <summary>"2 3\nZoom\n" → mode 2 of 3 named Zoom.</summary>
    public static bool TryParse(string content, out int mode, out int count, out string name)
    {
        mode = count = 0;
        name = "";
        var lines = content.Replace("\r", "").Split('\n');
        var nums = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (nums.Length < 2 || !int.TryParse(nums[0], out mode) || !int.TryParse(nums[1], out count)) return false;
        if (count < 1 || mode < 1 || mode > count) return false;
        name = lines.Length > 1 && lines[1].Trim().Length > 0 ? lines[1].Trim() : $"Mode {mode}";
        return true;
    }

    /// <summary>"● ○ ○" for mode 1 of 3.</summary>
    public static string Dots(int mode, int count)
    {
        var parts = new string[count];
        for (int i = 0; i < count; i++) parts[i] = i == mode - 1 ? "●" : "○";
        return string.Join("  ", parts);
    }

    // Build H: shown for 2.5 s, then faded out over 0.3 s. Content opacity 0.4 ("60% transparent": the dark
    // panel and its text are both drawn at 40%).
    // V30 build 3 (Digital Groceries 24 Nov, task list L6.4, on the 'Saved' overlay: "I barely notice and read it as its also very fast";
    // "Make all see through 5% more opaque"): every popup is drawn at 45%, and a confirmation stays 4.5 s. The touch ring
    // popup keeps 2.5 s (it answers a turn of the ring the user is looking at).
    internal const double ContentOpacity = 0.45;
    /// <summary>V36 item 36: the opacity the user chose (RingPopupLook; default = ContentOpacity), read each time the pop-up shows.</summary>
    internal static double CurrentOpacity => RingPopupLook.Opacity;
    internal static readonly TimeSpan ShowFor = TimeSpan.FromMilliseconds(2500);
    internal static readonly TimeSpan ConfirmationShowFor = TimeSpan.FromMilliseconds(4500);
    private const int FadeSteps = 10;
    private static readonly TimeSpan FadeStep = TimeSpan.FromMilliseconds(30);
    private Border? _panel;
    private DispatcherTimer? _fadeTimer;
    private int _fadeLeft;
    private bool _nativeSetUp;

    /// <summary>Build J: show a message in the popup (e.g. the smooth-rotate watchdog's), even when mode
    /// popups are turned off — it's about input that was stuck. Safe from any thread.</summary>
    public void ShowMessage(string message) =>
        Dispatcher.UIThread.Post(() =>
        {
            _lastContent = "";
            Show(0, 0, message);
        });

    /// <summary>Header line the ring-mode popup shows above the mode name.</summary>
    public const string RingHeader = "TOUCH RING";

    /// <summary>Confirmation overlay (ActionConfirmation): the very same window, size, position, opacity and
    /// timing as the ring-mode popup, with the app's name as header and a check mark where the mode dots
    /// are. Ignores the "RingModeHud" setting (that switch is about ring modes only). Safe from any thread;
    /// never takes focus.</summary>
    public void ShowConfirmation(string header, string message) =>
        Dispatcher.UIThread.Post(() =>
        {
            _lastContent = "";
            Show(0, 0, message, header, "✓", overOwnWindow: true);
        });

    /// <summary>v27 (Digital Groceries 13 Nov 15:52: pressing Save showed "Settings saved" over the Claude window, the last app in front):
    /// the bounds (global points) of this app's own window that a confirmation belongs to: the active one (a dialog such
    /// as the radial menu editor) or else the visible, not minimised main window. Wired by App; null when none is up.</summary>
    public static Func<Rect?>? OwnWindowBounds { get; set; }

    /// <summary>How long the last popup stays before it fades (tests only).</summary>
    internal TimeSpan LastShownFor { get; private set; }

    /// <summary>The popup window once it exists (tests only: screenshots).</summary>
    internal Window? PopupWindow => _window;

    /// <summary>Show a popup right now, on the calling (UI) thread (tests only).</summary>
    internal void ShowNowForTest(int mode, int count, string name, string header = RingHeader, string? dots = null, bool overOwnWindow = false) =>
        Show(mode, count, name, header, dots, overOwnWindow);

    private void Show(int mode, int count, string name, string header = RingHeader, string? dots = null, bool overOwnWindow = false)
    {
        try
        {
            EnsureWindow();
            _header!.Text = header;
            _name!.Text = name;
            _dots!.Text = dots ?? Dots(mode, count);

            // Where: centred over the frontmost app's window (Photoshop) when it's on the cursor's display,
            // else centred on the display holding the cursor (the pen moves it), else the primary display.
            // On macOS Avalonia's screen and window coordinates are global points with a top-left origin —
            // the same space as CGEventGetLocation and CGWindowListCopyWindowInfo bounds.
            // A confirmation for one of our own buttons (Save, Restore factory settings...) goes over our own window, never
            // over whatever other app happens to be frontmost (v27).
            var (target, where) = PickTarget(overOwnWindow);

            // Size: half as tall as wide; the text scales with it. V31 (TASKS #196, Digital Groceries 22 Nov 2026: the pop-up three
            // times its size): three times the area it had - it was a third of the target's width (at least 360 pt), now
            // that times the square root of 3 - and never wider than nine tenths of what it lies over.
            var (w, h) = PopupSize(target.Width);
            // V36 item 36: the size the user chose (Small / Medium / Large; Large is today's).
            double f = RingPopupLook.Factor(RingPopupLook.Size);
            (w, h) = (w * f, h * f);
            _window!.Width = w;
            _window.Height = h;
            _window.Position = new PixelPoint((int)(target.X + (target.Width - w) / 2), (int)(target.Y + (target.Height - h) / 2));

            _fadeTimer!.Stop();
            _panel!.Opacity = CurrentOpacity;
            if (!_window.IsVisible) _window.Show();
            SetUpNativeWindow();
            _hideTimer!.Stop();
            _hideTimer.Interval = header == RingHeader ? ShowFor : ConfirmationShowFor;
            LastShownFor = _hideTimer.Interval;
            _hideTimer.Start();
            AppLog.Info($"{(header == RingHeader ? "Ring mode popup" : "Confirmation popup")}: \"{name}\" ({mode}/{count}) on {where}, {w:0}x{h:0} pt at {_window.Position.X},{_window.Position.Y}.");
        }
        catch (Exception e)
        {
            AppLog.Warn("Ring mode popup failed", e);
        }
    }

    private (Rect Target, string Where) PickTarget(bool overOwnWindow = false)
    {
        if (overOwnWindow)
        {
            Rect? own = null;
            try { own = OwnWindowBounds?.Invoke(); }
            catch (Exception e) { AppLog.Warn("Confirmation popup: couldn't read the app window's position; using the display instead", e); }
            if (own is { } o && o.Width >= 200 && o.Height >= 150)
            {
                var ownScreen = _window!.Screens.ScreenFromPoint(new PixelPoint((int)o.Center.X, (int)o.Center.Y));
                var visibleOwn = ownScreen == null ? o
                    : o.Intersect(new Rect(ownScreen.WorkingArea.X, ownScreen.WorkingArea.Y, ownScreen.WorkingArea.Width, ownScreen.WorkingArea.Height));
                if (visibleOwn.Width >= 200 && visibleOwn.Height >= 150) return (visibleOwn, "the app's own window");
            }
        }
        var screens = _window!.Screens;
        var cursor = MacDesktop.CursorLocation();
        var cursorScreen = cursor is { } c ? screens.ScreenFromPoint(new PixelPoint((int)c.X, (int)c.Y)) : null;
        var screen = cursorScreen ?? screens.Primary ?? (screens.All.Count > 0 ? screens.All[0] : null);
        if (screen == null) return (new Rect(0, 0, 1200, 800), "no screen info");
        var area = new Rect(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height);
        var whereScreen = cursorScreen != null ? "the cursor's display" : "the primary display";

        if (MacDesktop.FrontmostWindowBounds() is { } win && win.Width >= 200 && win.Height >= 150)
        {
            var visible = win.Intersect(area);
            if (visible.Width >= 200 && visible.Height >= 150)
                return (visible, "the frontmost window");
        }
        return (area, whereScreen);
    }

    /// <summary>Make the popup click-through and allowed over full-screen apps and on every Space (macOS).
    /// Done once, after the native window exists. Never activates the app.</summary>
    private void SetUpNativeWindow()
    {
        if (_nativeSetUp || !OperatingSystem.IsMacOS()) return;
        _nativeSetUp = true;
        try
        {
            if (_window!.TryGetPlatformHandle() is Avalonia.Platform.IMacOSTopLevelPlatformHandle mac && mac.NSWindow != IntPtr.Zero)
                MacDesktop.MakeOverlay(mac.NSWindow);
        }
        catch (Exception e)
        {
            AppLog.Warn("Ring mode popup: couldn't make the window click-through", e);
        }
    }

    /// <summary>The pop-up's width and height over a window or display of the given width (see Show).</summary>
    internal static (double Width, double Height) PopupSize(double targetWidth)
    {
        double w = Math.Max(360, targetWidth / 3) * Math.Sqrt(3);
        w = Math.Min(w, Math.Max(360, targetWidth * 0.9));
        return (w, w * 0.5);
    }

    private void EnsureWindow()
    {
        if (_window != null) return;
        _name = new TextBlock
        {
            FontSize = 30,
            FontWeight = FontWeight.SemiBold,
            Foreground = OpenTabletArtist.Services.UiColors.SoftWhiteBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _header = new TextBlock
        {
            Text = RingHeader,
            FontSize = 9,
            Foreground = OpenTabletArtist.Services.UiColors.SoftWhiteBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _dots = new TextBlock
        {
            FontSize = 16,
            Foreground = OpenTabletArtist.Services.UiColors.SoftWhiteBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _panel = new Border
        {
            CornerRadius = new CornerRadius(18),
            Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)),
            Opacity = CurrentOpacity,
            IsHitTestVisible = false,
            // Viewbox scales the text with the panel, which is sized to a third of the target.
            Child = new Viewbox
            {
                Stretch = Stretch.Uniform,
                Margin = new Thickness(18, 10),
                Child = new StackPanel
                {
                    Spacing = 4,
                    Margin = new Thickness(12, 6),
                    Children =
                    {
                        _header,
                        _name,
                        _dots,
                    },
                },
            },
        };
        _window = new Window
        {
            WindowDecorations = WindowDecorations.None,
            Topmost = true,
            ShowActivated = false,
            ShowInTaskbar = false,
            CanResize = false,
            SizeToContent = SizeToContent.Manual,
            Background = Brushes.Transparent,
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent },
            Focusable = false,
            IsHitTestVisible = false,
            Title = "Ring mode",
            Content = _panel,
        };
        _hideTimer = new DispatcherTimer { Interval = ShowFor };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            _fadeLeft = FadeSteps;
            _fadeTimer!.Start();
        };
        _fadeTimer = new DispatcherTimer { Interval = FadeStep };
        _fadeTimer.Tick += (_, _) =>
        {
            _fadeLeft--;
            _panel!.Opacity = CurrentOpacity * Math.Max(0, _fadeLeft) / FadeSteps;
            if (_fadeLeft > 0) return;
            _fadeTimer.Stop();
            _window?.Hide();
            _panel.Opacity = CurrentOpacity;
        };
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _hideTimer?.Stop();
        _fadeTimer?.Stop();
        _window?.Close();
    }
}
