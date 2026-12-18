using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using OtdInterop;

namespace OpenTabletArtist.Services;

/// <summary>
/// Intuos Pro (2013) Touch Ring mode lights. Mark Wilczenski, PTH-651: the four lights should move
/// with the ring mode, as Wacom's driver did. Linux <c>wacom_led_control</c> (drivers/hid/wacom_sys.c,
/// the INTUOS5S–INTUOSPL branch, read 18 Dec 2026) sends the same 9-byte feature report our Intuos4
/// light uses, but byte 1 is only the light number 0–3 at the driver's default low brightness.
/// The wireless receiver is a different note and is not sent here.
/// </summary>
public sealed class IntuosProRingLeds : IDisposable
{
    public const int WacomVendorId = 0x056A;
    /// <summary>USB ids from Linux: 0x314 Pro S, 0x315 Pro M (PTH-651), 0x317 Pro L.</summary>
    public static readonly int[] ProductIds = { 0x314, 0x315, 0x317 };
    public const byte ReportId = 0x20;

    private readonly IDaemonCapabilities _daemon;
    private readonly IConnectionState _connection;
    private readonly Func<DateTime> _now;
    private readonly FileSystemWatcher? _watcher;
    private DateTime _lastSend = DateTime.MinValue;
    private string? _lastSent;
    private int _led;
    private bool _failed;
    private bool _busy;
    private bool _again;

    public IntuosProRingLeds(IDaemonCapabilities daemon, IConnectionState connection, Func<DateTime>? now = null)
    {
        _daemon = daemon;
        _connection = connection;
        _now = now ?? (() => DateTime.UtcNow);
        _daemon.TabletsChanged += OnTabletsChanged;
        _connection.PropertyChanged += OnConnectionChanged;
        _led = ReadLed(RingModeHud.StateFilePath);
        try
        {
            var dir = Path.GetDirectoryName(RingModeHud.StateFilePath)!;
            Directory.CreateDirectory(dir);
            _watcher = new FileSystemWatcher(dir, Path.GetFileName(RingModeHud.StateFilePath))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            _watcher.Changed += (_, _) => OnModeFile();
            _watcher.Created += (_, _) => OnModeFile();
            _watcher.Renamed += (_, _) => OnModeFile();
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception e)
        {
            AppLog.Warn("Intuos Pro ring lights: the mode file can't be watched.", e);
        }
        if (_connection.IsConnected) _ = ApplyAsync();
    }

    public static bool IsIntuosPro(int vendorId, int productId) =>
        vendorId == WacomVendorId && ProductIds.Contains(productId);

    /// <summary>9 bytes. Byte 1 is the light (0–3). The other bytes stay 0, which is the Linux default.</summary>
    public static byte[] BuildReport(int led) =>
        new byte[] { ReportId, (byte)(led & 3), 0, 0, 0, 0, 0, 0, 0 };

    /// <summary>
    /// The ring-mode file is 1-based ("2 4" is the second mode). The tablet's light is 0-based.
    /// A line "wheel N" for a wheel other than the Touch Ring is ignored.
    /// </summary>
    public static bool TryLed(string content, out int led)
    {
        led = 0;
        if (!RingModeHud.TryParse(content, out var mode, out _, out _)) return false;
        var lines = content.Replace("\r", "").Split('\n');
        if (lines.Length > 2 && lines[2].StartsWith("wheel ", StringComparison.Ordinal)
            && lines[2].Trim() != "wheel 0")
            return false;
        led = (mode - 1) & 3;
        return true;
    }

    private static int ReadLed(string path)
    {
        try
        {
            return File.Exists(path) && TryLed(File.ReadAllText(path), out var led) ? led : 0;
        }
        catch (IOException) { return 0; }
        catch (UnauthorizedAccessException) { return 0; }
    }

    private void OnModeFile()
    {
        try
        {
            if (!TryLed(File.ReadAllText(RingModeHud.StateFilePath), out var led)) return;
            _led = led;
            _ = ApplyAsync();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void OnTabletsChanged() { _lastSent = null; _failed = false; _ = ApplyAsync(); }

    private void OnConnectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(IConnectionState.IsConnected)) return;
        _lastSent = null;
        if (_connection.IsConnected) { _failed = false; _ = ApplyAsync(); }
    }

    public async Task ApplyAsync()
    {
        if (_failed || !_connection.IsConnected) return;
        if (_busy) { _again = true; return; }
        _busy = true;
        try
        {
            do
            {
                _again = false;
                var targets = PickInterfaces(await _daemon.GetDevicesAsync());
                if (targets.Count == 0) return;
                var wait = _lastSend + Intuos4StatusLed.MinInterval - _now();
                if (wait > TimeSpan.Zero) await Task.Delay(wait);
                var report = BuildReport(_led);
                var key = string.Join(",", targets.Select(t => $"{t.Vid}:{t.Pid}:{t.Iface}:{t.Count}"))
                    + ":" + Convert.ToHexString(report);
                if (key == _lastSent) continue;
                _lastSend = _now();
                bool allOk = true;
                foreach (var t in targets)
                {
                    var ok = t.Count > 1
                        ? await _daemon.SendFeatureReportToAllAsync(t.Vid, t.Pid, t.Iface, report)
                        : await _daemon.SendFeatureReportAsync(t.Vid, t.Pid, t.Iface, report);
                    allOk &= ok;
                }
                if (allOk)
                {
                    _lastSent = key;
                    AppLog.Info($"Intuos Pro ring light {_led + 1} set on {targets.Sum(t => t.Count)} tablet(s).");
                }
                else if (Intuos4StatusLed.LatchesFailure(_connection.IsConnected))
                {
                    _failed = true;
                    AppLog.Warn("Intuos Pro ring lights: a tablet didn't accept the note; not trying again until the app restarts.");
                }
            }
            while (_again && !_failed);
        }
        catch (Exception ex) when (!Intuos4StatusLed.LatchesFailure(_connection.IsConnected))
        {
            AppLog.Info($"Intuos Pro ring lights: connection dropped mid-send ({ex.Message}); will retry on reconnect.");
        }
        catch (Exception ex)
        {
            _failed = true;
            AppLog.Warn("Intuos Pro ring lights: sending failed; not trying again until the app restarts.", ex);
        }
        finally { _busy = false; }
    }

    public static IReadOnlyList<(int Vid, int Pid, string Iface, int Count)> PickInterfaces(JArray devices)
    {
        var eps = devices.OfType<JObject>()
            .Select(d => (Vid: d["VendorID"]?.Value<int>() ?? 0, Pid: d["ProductID"]?.Value<int>() ?? 0,
                          Feature: d["FeatureReportLength"]?.Value<int>() ?? 0,
                          Iface: d["DeviceAttributes"]?["USB_INTERFACE_NUMBER"]?.Value<string>()))
            .Where(d => IsIntuosPro(d.Vid, d.Pid) && d.Feature > 0 && d.Iface != null)
            .ToList();
        return eps.GroupBy(d => (d.Vid, d.Pid))
            .Select(g =>
            {
                var iface = g.OrderBy(d => int.TryParse(d.Iface, out var n) ? n : 99).First().Iface!;
                return (g.Key.Vid, g.Key.Pid, iface, g.Count(d => d.Iface == iface));
            })
            .ToList();
    }

    public void Dispose()
    {
        _daemon.TabletsChanged -= OnTabletsChanged;
        _connection.PropertyChanged -= OnConnectionChanged;
        _watcher?.Dispose();
    }
}
