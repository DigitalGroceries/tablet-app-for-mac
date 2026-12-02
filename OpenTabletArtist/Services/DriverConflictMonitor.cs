using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenTabletDriver.Plugin.Logging;
using OpenTabletArtist.Domain;
using OtdInterop;
// Aliases, not `using OtdHealth.Collector`: that namespace has its own DetectedDriver and
// ConflictingDriverParser, which would make the Domain ones ambiguous here.
using DriverStorePackage = OtdHealth.Collector.DriverStorePackage;
using DriverStorePackages = OtdHealth.Collector.DriverStorePackages;

namespace OpenTabletArtist.Services;

/// <summary>
/// Watches the daemon log for conflicting-driver warnings (#245) — shared by the Driver cleanup page
/// and the Home alert so they agree. Seeds from the daemon's buffered log on (re)connect, then tracks
/// live messages; dedupes by name and drops OTD's false positive on our own process.
/// </summary>
public partial class DriverConflictMonitor : ObservableObject, IDisposable
{
    private readonly IDaemonLogSource? _log;
    private readonly IConnectionState? _connection;
    private readonly Func<IReadOnlyList<DriverStorePackage>> _packageSource;

    /// <summary>The name OpenTabletDriver gives its Wacom detection (<c>WacomDriverInfoProvider.FriendlyName</c>).</summary>
    internal const string WacomDriverName = "Wacom";

    /// <summary>The conflicting drivers currently detected (one per manufacturer).</summary>
    public ObservableCollection<DetectedDriver> Drivers { get; } = new();
    [ObservableProperty] private bool _hasConflicts;

    /// <param name="packageSource">Every package in the Windows driver store; the real registry by default.</param>
    public DriverConflictMonitor(IDaemonLogSource? log = null, IConnectionState? connection = null,
        Func<IReadOnlyList<DriverStorePackage>>? packageSource = null,
        Func<IEnumerable<string?>>? processNames = null)
    {
        _log = log;
        _connection = connection;
        _packageSource = packageSource ?? DriverStorePackages.ReadAll;
        if (_log != null) _log.LogReceived += OnLogReceived;
        if (_connection != null)
        {
            _connection.PropertyChanged += OnConnectionChanged;
            if (_connection.IsConnected) _ = SeedAsync();
        }
        // MockTab idea: also look at what is actually running (macOS only; the daemon log covers the rest).
        if (processNames != null || (OperatingSystem.IsMacOS() && log != null))
        {
            _processNames = processNames ?? RunningProcessNames;
            _processTimer = new System.Threading.Timer(_ => ScanProcesses(), null, TimeSpan.FromSeconds(2), ProcessScanInterval);
        }
    }

    /// <summary>How often running processes are checked for another tablet driver.</summary>
    public static readonly TimeSpan ProcessScanInterval = TimeSpan.FromSeconds(15);
    private readonly Func<IEnumerable<string?>>? _processNames;
    private readonly System.Threading.Timer? _processTimer;
    private readonly HashSet<string> _processFound = new(StringComparer.Ordinal);

    /// <summary>Labels of other tablet drivers found running by the last process scan.</summary>
    public IReadOnlyList<string> RunningProcessLabels => _processFound.ToList();

    private static IEnumerable<string?> RunningProcessNames()
    {
        var list = new List<string?>();
        foreach (var p in System.Diagnostics.Process.GetProcesses())
        {
            try { list.Add(p.ProcessName); } catch { /* exited */ }
            finally { p.Dispose(); }
        }
        return list;
    }

    /// <summary>One running-process scan; adds or removes "running" detections. Public for tests.</summary>
    public void ScanProcesses()
    {
        IReadOnlyList<string> labels, names;
        try
        {
            var live = (_processNames ?? RunningProcessNames)().ToList();
            labels = ConflictProcessMatcher.MatchedLabels(live);
            names = ConflictProcessMatcher.MatchedNames(live);
        }
        catch (Exception ex) { AppLog.Debug("Running-process conflict scan failed.", ex); return; }
        void Apply()
        {
            var now = new HashSet<string>(labels, StringComparer.Ordinal);
            foreach (var gone in _processFound.Where(l => !now.Contains(l)).ToList())
            {
                _processFound.Remove(gone);
                var d = Drivers.FirstOrDefault(x => x.Name == gone);
                if (d != null) Drivers.Remove(d);
            }
            for (int i = 0; i < labels.Count; i++)
            {
                var label = labels[i];
                if (_processFound.Contains(label) || Drivers.Any(d => d.Name == label)) continue;
                _processFound.Add(label);
                Drivers.Add(new DetectedDriver(label, Blocking: false, Flaky: true, Uncertain: false,
                    Processes: names.Count > i ? names[i] : label, WikiUrl: "",
                    Detail: Localizer.Te("conflict.process.detail",
                        "This program is running now and may grab the tablet at the same time. Quit it or uninstall that driver.")));
            }
            HasConflicts = Drivers.Count > 0;
        }
        // V32 (2 Dec 2026): this runs on a timer thread. When the UI thread's dispatcher is already gone (the app quitting, or a
        // headless test session that ended), Post threw a NullReferenceException on that thread and took the whole process down
        // (seen on GitHub's macOS runner: exit 134). Without a UI thread there is nothing left to show the result on, so the scan is
        // dropped and logged.
        if (Dispatcher.UIThread.CheckAccess()) Apply(); else PostOrDrop(Apply, "running-process scan");
    }

    /// <summary>Hand work to the UI thread from a timer or driver thread. When the UI thread's dispatcher is already gone (the app
    /// quitting, or a headless test session that ended), Post threw a NullReferenceException on that thread and took the whole
    /// process down (V32, 2 Dec 2026: seen on GitHub's macOS runner, exit 134). With no UI thread there is nothing to show the result
    /// on, so it is dropped and logged.</summary>
    /// <summary>How work reaches the UI thread; tests replace it.</summary>
    internal static Action<Action> PostToUi = work => Dispatcher.UIThread.Post(work);

    private static void PostOrDrop(Action work, string what)
    {
        try { PostToUi(work); }
        catch (Exception ex) { AppLog.Debug($"Driver conflicts: the UI thread is gone, so the {what} result is dropped.", ex); }
    }

    private void OnConnectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IConnectionState.IsConnected) && _connection!.IsConnected)
            _ = SeedAsync();
    }

    private async Task SeedAsync()
    {
        if (_log == null) return;
        var log = await _log.GetCurrentLogAsync();
        PostOrDrop(() =>
        {
            foreach (var d in Drivers.Where(d => !_processFound.Contains(d.Name)).ToList()) Drivers.Remove(d);
            foreach (var m in log) Add(ConflictingDriverParser.TryParse(m));
            HasConflicts = Drivers.Count > 0;
        }, "driver log");
    }

    private void OnLogReceived(LogMessage message) =>
        PostOrDrop(() =>
        {
            if (Add(ConflictingDriverParser.TryParse(message)))
                HasConflicts = Drivers.Count > 0;
        }, "driver message");

    private bool Add(DetectedDriver? driver)
    {
        // Skip OTD's false positive on our own app, and dedupe by manufacturer name.
        if (driver == null || driver.IsSelfMatch) return false;
        if (Drivers.Any(d => d.Name == driver.Name)) return false;
        Drivers.Add(WithPackages(driver));
        return true;
    }

    /// <summary>OTD says only that "Wacom" appeared somewhere in the driver list, never which package. For
    /// that one driver, name the packages. Any failure leaves the warning exactly as the daemon sent it.</summary>
    private DetectedDriver WithPackages(DetectedDriver driver)
    {
        if (driver.Name != WacomDriverName) return driver;
        try
        {
            return driver with { Packages = DriverStorePackages.Matching(_packageSource(), DriverStorePackages.Wacom) };
        }
        catch (Exception ex)
        {
            AppLog.Debug("Couldn't list the driver-store packages behind the Wacom detection.", ex);
            return driver;
        }
    }

    public void Dispose()
    {
        _processTimer?.Dispose();
        if (_log != null) _log.LogReceived -= OnLogReceived;
        if (_connection != null) _connection.PropertyChanged -= OnConnectionChanged;
    }
}
