using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.ComponentModel;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OtdInterop;

namespace OpenTabletArtist.ViewModels;

/// <summary>
/// View model for the Diagnostics page (live pen data). Page-VM split (#14 phase 2):
/// owns the debug-report subscription lifecycle. Depends on <see cref="IDaemonDebugSession"/>
/// (the report stream + debug toggle) and, optionally, on <see cref="IConnectionState"/> to
/// self-sync <see cref="IsConnected"/> (gates Start; drives the not-connected warning). The
/// shell calls <see cref="StopDebuggingAsync"/> on page-leave (#19), with <see cref="Dispose"/>
/// as a backstop.
/// </summary>
public partial class DiagnosticsViewModel : ObservableObject, IDisposable
{
    private readonly IDaemonDebugSession _daemon;
    private readonly IConnectionState? _connection;
    private readonly IDeviceData? _deviceData;
    private double _reportPeriodEma;
    private DateTime _lastReportTime;

    // Synced from the session's IConnectionState when provided (gates Start; drives the
    // not-connected warning). Stays settable so tests can simulate connection state directly.
    // ---- One-click diagnostic file (idea from MockTab). Saved to the Desktop; the path shows here.
    /// <summary>Names of other tablet drivers found (set by the shell), for the summary.</summary>
    public Func<IReadOnlyList<string>>? ConflictLabels { get; set; }
    /// <summary>Daemon version for the summary (set by the shell).</summary>
    public Func<string?>? DaemonVersion { get; set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDiagnosticFile))]
    private string _diagnosticFilePath = "";
    [ObservableProperty] private string _diagnosticStatus = "";
    public bool HasDiagnosticFile => !string.IsNullOrEmpty(DiagnosticFilePath);
    public string DiagnosticTitle => Localizer.Te("diag.zip.title", "Diagnostic file");
    public string DiagnosticDescription => Localizer.Te("diag.zip.description",
        "Makes one zip with a summary, the app and driver logs, your settings, the connected tablets and your mice and keyboards (name, IDs, connection and driver), for a GitHub issue. Serial numbers, Bluetooth addresses and your user name are removed.");
    public string DiagnosticButton => Localizer.Te("diag.zip.button", "Create diagnostic file");
    public string RevealLabel => Localizer.Te("backup.auto.folder", "Show in Finder");

    /// <summary>What a diagnostic file or report needs from the app: the connected tablets, other tablet
    /// drivers found and the driver version. Also used by the Report sheet (app window, pen menu, app menu).</summary>
    public (List<string> Devices, IReadOnlyList<string> Conflicts, string? Version) ReportInputs() => (
        _deviceData?.DetectedTablets.Select(t => $"{t.Name} — area {t.Area}, pressure {t.Pressure}, buttons {t.Buttons}").ToList()
            ?? new List<string>(),
        ConflictLabels?.Invoke() ?? Array.Empty<string>(),
        DaemonVersion?.Invoke());

    [RelayCommand]
    private async Task CreateDiagnosticFile()
    {
        DiagnosticStatus = Localizer.Te("diag.zip.working", "Creating…");
        try
        {
            var (devices, conflicts, version) = ReportInputs();
            var path = await Task.Run(() => DiagnosticBundle.Create(DiagnosticBundle.DefaultFolder(), devices, conflicts, version));
            DiagnosticFilePath = path;
            DiagnosticStatus = Localizer.Te("diag.zip.done", "Diagnostic file saved on your Desktop:");
            _lastDevices = devices; _lastVersion = version;
            ReportSummary = $"App {SettingsBundle.AppVersion} · " + (devices.Count == 0 ? "no tablet" : string.Join(", ", devices));
            IsReportOpen = true;
            ActionConfirmation.Show("confirm.diagnostic_created", "Diagnostic file created");
        }
        catch (Exception ex)
        {
            AppLog.Warn("Diagnostic file failed.", ex);
            DiagnosticFilePath = "";
            DiagnosticStatus = Localizer.Te("diag.zip.failed", "Couldn't create the diagnostic file: {error}").Replace("{error}", ex.Message);
        }
    }

    // ---- Apple crash-report style: after Create, a report panel with Add screenshots / Send / Cancel.
    [ObservableProperty] private bool _isReportOpen;
    [ObservableProperty] private string _reportSummary = "";
    /// <summary>Opens an image picker (set by the view). Null in tests unless supplied.</summary>
    public Func<Task<IReadOnlyList<string>>>? PickImages { get; set; }
    /// <summary>Opens a URL (defaults to the browser); swappable for tests.</summary>
    public Action<string> OpenUrl { get; set; } = PlatformShell.OpenUrl;
    /// <summary>Reveals a file (defaults to Finder); swappable for tests.</summary>
    public Action<string> Reveal { get; set; } = PlatformShell.RevealInFileManager;
    private List<string> _lastDevices = new();
    private string? _lastVersion;
    public string ReportTitle => Localizer.Te("diag.report.title", "Send diagnostic report to the team?");
    public string ReportText => Localizer.Te("diag.report.text", "The report has serial numbers and your user name removed. Send opens a new GitHub issue with the details filled in and shows the file in Finder: drag it into the issue and press Create. Cancel keeps the file on your Desktop and sends nothing.");
    public string AddScreenshotsLabel => Localizer.Te("diag.report.screenshots", "Add screenshots…");
    public string SendLabel => Localizer.Te("diag.report.send", "Send");
    public string CancelLabel => Localizer.Te("diag.report.cancel", "Cancel");

    [RelayCommand]
    private async Task AddScreenshots()
    {
        if (!HasDiagnosticFile || PickImages == null) return;
        var picked = await PickImages();
        if (picked.Count == 0) return;
        var n = await Task.Run(() => DiagnosticBundle.AddScreenshots(DiagnosticFilePath, picked));
        ReportSummary += "\n" + Localizer.Te("diag.report.added", "Screenshots added: {n}").Replace("{n}", n.ToString());
        if (n > 0) ActionConfirmation.Show("confirm.screenshots_added", "Screenshots added");
    }

    [RelayCommand]
    private void SendReport()
    {
        if (!HasDiagnosticFile) return;
        OpenUrl(DiagnosticBundle.IssueUrl(System.IO.Path.GetFileName(DiagnosticFilePath), _lastVersion, _lastDevices));
        Reveal(DiagnosticFilePath);
        IsReportOpen = false;
        DiagnosticStatus = Localizer.Te("diag.report.sent", "Opened the GitHub issue page. Drag the file in and press Create to send it.");
    }

    [RelayCommand]
    private void CancelReport()
    {
        IsReportOpen = false;
        DiagnosticStatus = Localizer.Te("diag.zip.done", "Diagnostic file saved on your Desktop:");
    }

    [RelayCommand]
    private void RevealDiagnosticFile()
    {
        if (HasDiagnosticFile) PlatformShell.RevealInFileManager(DiagnosticFilePath);
    }

    [ObservableProperty] private bool _isConnected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDebugReportRate))]
    private bool _isDebugging;
    [ObservableProperty] private string _lastReportRaw = "";
    [ObservableProperty] private string _lastReportFormatted = "";
    [ObservableProperty] private int _reportCount;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDebugReportRate))]
    private string _debugReportRate = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DebugTabletLabel))]
    private string _debugTabletName = "";
    [ObservableProperty] private string _debugReportType = "";
    [ObservableProperty] private double _debugPenX;
    [ObservableProperty] private double _debugPenY;
    [ObservableProperty] private double _debugPenPressure;
    [ObservableProperty] private double _debugMaxX;
    [ObservableProperty] private double _debugMaxY;
    [ObservableProperty] private double _debugMaxPressure;
    [ObservableProperty] private double _debugDigitizerWidth;
    [ObservableProperty] private double _debugDigitizerHeight;
    [ObservableProperty] private bool _debugHasPosition;
    [ObservableProperty] private double _debugTiltX;
    [ObservableProperty] private double _debugTiltY;
    [ObservableProperty] private double _debugPressurePercent;
    [ObservableProperty] private double _debugTiltAzimuth;
    [ObservableProperty] private double _debugTiltAltitude;
    [ObservableProperty] private string _debugPenButtons = "";
    [ObservableProperty] private string _debugNearProximity = "";
    [ObservableProperty] private string _debugHoverDistance = "";

    /// <summary>What the page actually shows for the tablet, so the row is never blank.
    ///
    /// <see cref="DebugTabletName"/> is "" until a report names a tablet — on first load and again on
    /// every StartDebugging. The view used to lean on a binding FallbackValue for that, but a
    /// FallbackValue only fires when a binding fails to RESOLVE; "" resolves fine, so the row rendered
    /// as nothing at all and the user got an empty gap where a name or "No tablet" belonged.</summary>
    public string DebugTabletLabel =>
        string.IsNullOrWhiteSpace(DebugTabletName) ? "No tablet" : DebugTabletName;

    /// <summary>Whether there is a report rate worth showing — and, with it, the separator in front of it.
    ///
    /// The same empty-string trap one step along: <see cref="DebugReportRate"/> stays "" until the EMA
    /// produces a rate above 0, so for the first report or two of a session the row drew its " | "
    /// separator against nothing. Gated on IsDebugging too, because the rate is not cleared when
    /// debugging stops.</summary>
    public bool ShowDebugReportRate => IsDebugging && !string.IsNullOrWhiteSpace(DebugReportRate);

    public DiagnosticsViewModel(IDaemonDebugSession daemon, IConnectionState? connection = null, IDeviceData? deviceData = null)
    {
        _daemon = daemon;
        _connection = connection;
        _deviceData = deviceData;
        // V35 #357: the Diagnostic file card follows a language change too (it stayed in the old language).
        Localizer.LanguageChanged += OnLanguageChanged;
        if (_connection != null)
        {
            IsConnected = _connection.IsConnected;
            _connection.PropertyChanged += OnConnectionChanged;
        }
        if (_deviceData != null)
        {
            _deviceData.DataLoaded += OnDeviceDataLoaded;
            _deviceData.PropertyChanged += OnDeviceDataPropertyChanged;
        }
    }

    private void OnConnectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IConnectionState.IsConnected))
            IsConnected = _connection!.IsConnected;
    }

    private void OnDeviceDataLoaded()
    {
        // Connected-tablet set may have changed → refresh the picker (#190).
        OnPropertyChanged(nameof(TabletNames));
        OnPropertyChanged(nameof(ShowTabletPicker));
        OnPropertyChanged(nameof(SelectedTablet));
    }

    private void OnDeviceDataPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IDeviceData.ActiveTabletName))
            OnPropertyChanged(nameof(SelectedTablet));
    }

    // --- Active-tablet picker (#190 phase 3): shown only when more than one tablet is connected ---

    public IReadOnlyList<string> TabletNames => _deviceData?.DetectedTablets.Select(t => t.Name).ToList() ?? [];
    public bool ShowTabletPicker => (_deviceData?.DetectedTablets.Count ?? 0) > 1;
    public string? SelectedTablet
    {
        get => _deviceData?.ActiveTabletName;
        set { if (value != null) _deviceData?.SetActiveTablet(value); }
    }

    /// <summary>With more than one tablet connected, the daemon's debug stream interleaves all of them;
    /// show only the active tablet's reports (#190 phase 4). With 0/1 tablet, or no active tablet, show
    /// everything (preserves the prior single-tablet behavior).</summary>
    private bool ShouldIgnoreReportFrom(string? tabletName)
    {
        var active = _deviceData?.ActiveTabletName;
        return active != null
            && (_deviceData?.DetectedTablets.Count ?? 0) > 1
            && tabletName != null
            && tabletName != active;
    }

    [RelayCommand]
    private async Task ToggleDebugging()
    {
        if (IsDebugging)
            await StopDebuggingAsync();
        else
            await StartDebuggingAsync();
    }

    private async Task StartDebuggingAsync()
    {
        if (IsDebugging || !IsConnected) return;

        // Enable the daemon stream first; only subscribe if it succeeds. If the RPC throws
        // or the daemon disconnects, a subscribe-before-enable would leak the handler (with
        // IsDebugging still false), and a later Start would double-subscribe. (#39)
        try
        {
            await _daemon.SetTabletDebugAsync(true);
        }
        catch
        {
            return;
        }

        // Idempotent subscribe: removing a non-subscribed handler is a no-op, so this
        // guarantees exactly one subscription even if something slips past the guards.
        _daemon.DeviceReport -= OnDeviceReport;
        _daemon.DeviceReport += OnDeviceReport;
        IsDebugging = true;
        ReportCount = 0;
        LastReportRaw = "";
        LastReportFormatted = "";
        DebugReportRate = "";
        DebugTabletName = "";
        DebugReportType = "";
        DebugPenX = 0; DebugPenY = 0; DebugPenPressure = 0; DebugPressurePercent = 0;
        DebugMaxX = 0; DebugMaxY = 0; DebugMaxPressure = 0;
        DebugDigitizerWidth = 0; DebugDigitizerHeight = 0;
        DebugHasPosition = false;
        DebugTiltX = 0; DebugTiltY = 0; DebugTiltAzimuth = 0; DebugTiltAltitude = 0;
        DebugPenButtons = ""; DebugNearProximity = ""; DebugHoverDistance = "";
        _reportPeriodEma = 0;
        _lastReportTime = DateTime.MinValue;
    }

    /// <summary>Stops debugging and disables the daemon's debug stream. Public so the shell can call it on page-leave.</summary>
    public async Task StopDebuggingAsync()
    {
        if (!IsDebugging) return;
        _daemon.DeviceReport -= OnDeviceReport;
        IsDebugging = false;
        try { await _daemon.SetTabletDebugAsync(false); } catch { }
    }

    private void OnDeviceReport(JObject data)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            // Drop reports from non-active tablets when several are connected (#190 phase 4), before
            // they inflate the count / rate.
            var reportTablet = data["Tablet"]?["Properties"]?["Name"]?.ToString();
            if (ShouldIgnoreReportFrom(reportTablet)) return;

            ReportCount++;

            // Report rate (EMA)
            var now = DateTime.UtcNow;
            if (_lastReportTime != DateTime.MinValue)
            {
                var deltaMs = (now - _lastReportTime).TotalMilliseconds;
                _reportPeriodEma = DiagnosticsMath.UpdateReportPeriodEma(_reportPeriodEma, deltaMs);
                var hz = DiagnosticsMath.ReportRateHz(_reportPeriodEma);
                if (hz > 0) DebugReportRate = $"{hz} Hz";
            }
            _lastReportTime = now;

            // Tablet name
            var tabletName = data["Tablet"]?["Properties"]?["Name"]?.ToString();
            if (tabletName != null) DebugTabletName = tabletName;

            // Report type
            var path = data["Path"]?.ToString();
            if (path != null) DebugReportType = path.Split('.').LastOrDefault() ?? path;

            // Digitizer specs (for visualizer scaling)
            var digi = data["Tablet"]?["Properties"]?["Specifications"]?["Digitizer"];
            if (digi != null)
            {
                var maxX = digi["MaxX"]?.Value<double>() ?? 0;
                var maxY = digi["MaxY"]?.Value<double>() ?? 0;
                var digiW = digi["Width"]?.Value<double>() ?? 0;
                var digiH = digi["Height"]?.Value<double>() ?? 0;
                if (maxX > 0) DebugMaxX = maxX;
                if (maxY > 0) DebugMaxY = maxY;
                if (digiW > 0) DebugDigitizerWidth = digiW;
                if (digiH > 0) DebugDigitizerHeight = digiH;
            }

            // Max pressure from pen specs
            var pen = data["Tablet"]?["Properties"]?["Specifications"]?["Pen"];
            if (pen != null)
            {
                var maxP = pen["MaxPressure"]?.Value<double>() ?? 0;
                if (maxP > 0) DebugMaxPressure = maxP;
            }

            var reportData = data["Data"];
            if (reportData == null) return;

            // Raw bytes
            var rawBase64 = reportData["Raw"]?.ToString();
            if (rawBase64 != null)
                LastReportRaw = DiagnosticsMath.FormatRawHex(rawBase64);

            // Position for visualizer
            var pos = reportData["Position"];
            if (pos != null)
            {
                DebugPenX = pos["X"]?.Value<double>() ?? 0;
                DebugPenY = pos["Y"]?.Value<double>() ?? 0;
                DebugHasPosition = true;
            }

            // Pressure
            var pressure = reportData["Pressure"];
            if (pressure != null)
            {
                DebugPenPressure = pressure.Value<double>();
                DebugPressurePercent = DiagnosticsMath.PressurePercent(DebugPenPressure, DebugMaxPressure);
            }

            // Tilt
            var tilt = reportData["Tilt"];
            if (tilt != null)
            {
                DebugTiltX = tilt["X"]?.Value<double>() ?? 0;
                DebugTiltY = tilt["Y"]?.Value<double>() ?? 0;
                DebugTiltAzimuth = DiagnosticsMath.TiltAzimuthDegrees(DebugTiltX, DebugTiltY);
                DebugTiltAltitude = DiagnosticsMath.TiltAltitudeDegrees(DebugTiltX, DebugTiltY);
            }

            // Pen buttons
            var buttons = reportData["PenButtons"];
            if (buttons is JArray btnArr)
                DebugPenButtons = string.Join("  ", btnArr.Select((b, i) => $"{i + 1}: {b}"));

            // Formatted fields
            var lines = new List<string>();
            if (pos != null) lines.Add($"Position: [{pos["X"]}, {pos["Y"]}]");
            if (pressure != null) lines.Add($"Pressure: {pressure}");
            if (buttons != null) lines.Add($"PenButtons: {buttons}");
            if (tilt != null)
            {
                lines.Add($"Tilt: [{tilt["X"]}, {tilt["Y"]}]");
                lines.Add($"Azimuth: {DebugTiltAzimuth:F1}°  Altitude: {DebugTiltAltitude:F1}°");
            }
            var aux = reportData["AuxButtons"];
            if (aux != null) lines.Add($"AuxButtons: {aux}");
            var proximity = reportData["NearProximity"];
            if (proximity != null)
            {
                DebugNearProximity = proximity.Value<bool>() ? "Yes" : "No";
                lines.Add($"NearProximity: {proximity}");
            }
            var hover = reportData["HoverDistance"];
            if (hover != null)
            {
                DebugHoverDistance = hover.ToString();
                lines.Add($"HoverDistance: {hover}");
            }

            LastReportFormatted = string.Join("\n", lines);
        });
    }

    private void OnLanguageChanged() => OnPropertyChanged(string.Empty);

    public void Dispose()
    {
        Localizer.LanguageChanged -= OnLanguageChanged;
        if (_connection != null)
            _connection.PropertyChanged -= OnConnectionChanged;
        if (_deviceData != null)
        {
            _deviceData.DataLoaded -= OnDeviceDataLoaded;
            _deviceData.PropertyChanged -= OnDeviceDataPropertyChanged;
        }
        if (IsDebugging)
        {
            _daemon.DeviceReport -= OnDeviceReport;
            try { _daemon.SetTabletDebugAsync(false).Wait(2000); } catch { }
        }
    }
}
