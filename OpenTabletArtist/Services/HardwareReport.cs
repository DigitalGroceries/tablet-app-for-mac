using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenTabletArtist.Services;

/// <summary>One screen as macOS arranges it: position and size in points on the desktop, pixels, physical size,
/// main / built-in, rotation. No serial number.</summary>
public sealed record ScreenInfo(int Number, double X, double Y, double Width, double Height,
    long PixelsWide, long PixelsHigh, double WidthMm, double HeightMm, bool Main, bool BuiltIn, double Rotation,
    uint VendorId, uint ModelId);

/// <summary>
/// TASKS #336 (Digital Groceries, 14 Dec 2026: "We should have full system hardware configuration with models and screen
/// sizes. As usual we dont need any personal information ans serial numbers or machine ID. Make the report file collect
/// that extra information."): the "Mac and screens" and "USB devices" sections of the report's summary.txt.
/// Found while answering GitHub #126 (a trackpad problem that only shows with the MacBook lid closed and one external
/// screen): until then the report held only the tablet's mapped area, not the screens, their sizes or their arrangement.
///
/// macOS sources: <c>system_profiler SPHardwareDataType SPDisplaysDataType -json</c>, <c>system_profiler
/// SPUSBHostDataType SPUSBDataType -json</c>, <c>ioreg -r -k AppleClamshellState -d 1</c> (lid) and CoreGraphics for
/// the arrangement. Privacy: every field is taken from an ALLOW list, so serial numbers, hardware UUIDs, provisioning
/// IDs, location IDs and display serials are never read into the text at all; owner names in device names are removed.
/// All formatting is in pure functions over the command output, unit-tested with sample output that contains serials.
/// </summary>
public static class HardwareReport
{
    // ---------- Collecting (runs the commands; everything fails soft) ----------

    /// <summary>"Mac and screens" section, ready for summary.txt. Never throws.</summary>
    public static string CollectMacAndScreens()
    {
        try
        {
            if (!OperatingSystem.IsMacOS()) return "  (not available on this system yet)";
            var sp = InputDeviceReport.RunTool("/usr/sbin/system_profiler",
                new[] { "SPHardwareDataType", "SPDisplaysDataType", "-json" }, 20000);
            var lid = InputDeviceReport.RunTool("/usr/sbin/ioreg", new[] { "-r", "-k", "AppleClamshellState", "-d", "1" }, 4000);
            return FormatMacAndScreens(sp, ArrangedScreens(), lid);
        }
        catch (Exception ex)
        {
            AppLog.Debug("Diagnostics: Mac and screens section failed", ex);
            return "  (could not be read: " + ex.GetType().Name + ")";
        }
    }

    /// <summary>"USB devices" section, ready for summary.txt. Never throws.</summary>
    public static string CollectUsb()
    {
        try
        {
            if (!OperatingSystem.IsMacOS()) return "  (not available on this system yet)";
            var usb = InputDeviceReport.RunTool("/usr/sbin/system_profiler",
                new[] { "SPUSBHostDataType", "SPUSBDataType", "-json" }, 20000);
            return FormatUsb(usb);
        }
        catch (Exception ex)
        {
            AppLog.Debug("Diagnostics: USB section failed", ex);
            return "  (could not be read: " + ex.GetType().Name + ")";
        }
    }

    // ---------- CoreGraphics: how the screens are arranged ----------

    const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    [StructLayout(LayoutKind.Sequential)] struct CGRect { public double X, Y, W, H; }
    [StructLayout(LayoutKind.Sequential)] struct CGSize { public double W, H; }
    [DllImport(CG)] static extern int CGGetActiveDisplayList(uint max, [Out] uint[] ids, out uint count);
    [DllImport(CG)] static extern CGRect CGDisplayBounds(uint id);
    [DllImport(CG)] static extern int CGDisplayIsMain(uint id);
    [DllImport(CG)] static extern int CGDisplayIsBuiltin(uint id);
    [DllImport(CG)] static extern nuint CGDisplayPixelsWide(uint id);
    [DllImport(CG)] static extern nuint CGDisplayPixelsHigh(uint id);
    [DllImport(CG)] static extern CGSize CGDisplayScreenSize(uint id);
    [DllImport(CG)] static extern double CGDisplayRotation(uint id);
    [DllImport(CG)] static extern uint CGDisplayVendorNumber(uint id);
    [DllImport(CG)] static extern uint CGDisplayModelNumber(uint id);

    static List<ScreenInfo> ArrangedScreens()
    {
        var list = new List<ScreenInfo>();
        try
        {
            var ids = new uint[16];
            if (CGGetActiveDisplayList(16, ids, out var n) != 0) return list;
            for (int i = 0; i < n; i++)
            {
                var id = ids[i];
                var b = CGDisplayBounds(id);
                var mm = CGDisplayScreenSize(id);
                list.Add(new ScreenInfo(i + 1, b.X, b.Y, b.W, b.H, (long)CGDisplayPixelsWide(id), (long)CGDisplayPixelsHigh(id),
                    mm.W, mm.H, CGDisplayIsMain(id) != 0, CGDisplayIsBuiltin(id) != 0, CGDisplayRotation(id),
                    CGDisplayVendorNumber(id), CGDisplayModelNumber(id)));
            }
        }
        catch (Exception ex) { AppLog.Debug("Diagnostics: screen arrangement failed", ex); }
        return list;
    }

    // ---------- Formatting (pure) ----------

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Only these fields of SPHardwareDataType are ever shown (no serial, no UUID, no provisioning ID).</summary>
    static readonly (string Key, string Label)[] HardwareFields =
    {
        ("machine_name", "Model"), ("machine_model", "Model identifier"), ("chip_type", "Chip"),
        ("cpu_type", "Processor"), ("number_processors", "Cores"), ("physical_memory", "Memory"),
    };

    /// <summary>Only these fields of each display in SPDisplaysDataType are ever shown (no display serial).</summary>
    static readonly (string Key, string Label)[] DisplayFields =
    {
        ("_spdisplays_resolution", "Resolution"), ("_spdisplays_pixels", "Pixels"), ("spdisplays_display_type", "Type"),
        ("spdisplays_connection_type", "Connection"), ("spdisplays_main", "Main"), ("spdisplays_mirror", "Mirror"),
        ("spdisplays_online", "Online"), ("spdisplays_rotation", "Rotation"), ("_spdisplays_display-vendor-id", "Vendor ID"),
        ("_spdisplays_display-product-id", "Product ID"), ("_spdisplays_display-year", "Year"),
    };

    internal static string FormatMacAndScreens(string? systemProfilerJson, IReadOnlyList<ScreenInfo> screens, string? clamshellIoreg)
    {
        var sb = new StringBuilder();
        JsonElement root = default;
        bool parsed = false;
        if (!string.IsNullOrWhiteSpace(systemProfilerJson))
            try { root = JsonDocument.Parse(systemProfilerJson).RootElement; parsed = true; } catch { }

        // The Mac
        if (parsed && root.TryGetProperty("SPHardwareDataType", out var hw) && hw.ValueKind == JsonValueKind.Array)
            foreach (var item in hw.EnumerateArray())
                foreach (var (key, label) in HardwareFields)
                    if (Text(item, key) is { } v) sb.AppendLine($"  {label}: {(key == "number_processors" ? Cores(v) : v)}");
        if (sb.Length == 0) sb.AppendLine("  Mac model: (not read)");

        // Lid
        sb.AppendLine("  Lid: " + LidState(clamshellIoreg));

        // Screens as macOS names them (graphics, resolution, connection)
        sb.AppendLine();
        sb.AppendLine("  Screens (as System Information lists them):");
        int named = 0;
        if (parsed && root.TryGetProperty("SPDisplaysDataType", out var gpus) && gpus.ValueKind == JsonValueKind.Array)
            foreach (var gpu in gpus.EnumerateArray())
            {
                var gpuName = Text(gpu, "sppci_model") ?? Text(gpu, "_name") ?? "graphics";
                sb.AppendLine($"    Graphics: {gpuName}");
                if (!gpu.TryGetProperty("spdisplays_ndrvs", out var ds) || ds.ValueKind != JsonValueKind.Array) continue;
                foreach (var d in ds.EnumerateArray())
                {
                    named++;
                    var name = ScreenName(Text(d, "_name"));   // V35 #348
                    sb.AppendLine($"    - {name}");
                    foreach (var (key, label) in DisplayFields)
                        if (Text(d, key) is { } v) sb.AppendLine($"        {label}: {Pretty(v)}");
                }
            }
        if (named == 0) sb.AppendLine("    (not read)");

        // Arrangement
        sb.AppendLine();
        sb.AppendLine("  Arrangement (desktop points; x,y is the top-left corner, the main screen starts at 0,0):");
        if (screens.Count == 0) sb.AppendLine("    (not read)");
        foreach (var s in screens.OrderBy(s => s.Y).ThenBy(s => s.X))
        {
            var inches = Math.Sqrt(s.WidthMm * s.WidthMm + s.HeightMm * s.HeightMm) / 25.4;
            var flags = new List<string>();
            if (s.Main) flags.Add("main");
            flags.Add(s.BuiltIn ? "built-in" : "external");
            if (s.Rotation != 0) flags.Add($"rotated {s.Rotation.ToString("0", Inv)}°");
            sb.AppendLine(string.Format(Inv,
                "    Screen {0} ({1}): at {2:0},{3:0}, {4:0} x {5:0} points = {6} x {7} pixels, {8:0} x {9:0} mm ({10:0.0} in), vendor {11}, model {12}",
                s.Number, string.Join(", ", flags), s.X, s.Y, s.Width, s.Height, s.PixelsWide, s.PixelsHigh,
                s.WidthMm, s.HeightMm, inches, s.VendorId, s.ModelId));
        }
        if (screens.Count > 0)
        {
            var minX = screens.Min(s => s.X); var minY = screens.Min(s => s.Y);
            var maxX = screens.Max(s => s.X + s.Width); var maxY = screens.Max(s => s.Y + s.Height);
            sb.AppendLine(string.Format(Inv, "    Whole desktop: {0:0},{1:0} to {2:0},{3:0} ({4:0} x {5:0} points)",
                minX, minY, maxX, maxY, maxX - minX, maxY - minY));
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Only these fields of each USB device are shown (no serial number, no location ID).</summary>
    static readonly string[] UsbNameKeys = { "_name" };
    static readonly (string[] Keys, string Label)[] UsbFields =
    {
        (new[] { "manufacturer", "USBDeviceKeyVendorName" }, "maker"),
        (new[] { "vendor_id", "USBDeviceKeyVendorID" }, "vendor"),
        (new[] { "product_id", "USBDeviceKeyProductID" }, "product"),
        (new[] { "device_speed", "USBDeviceKeyLinkSpeed" }, "speed"),
    };

    internal static string FormatUsb(string? systemProfilerJson)
    {
        if (string.IsNullOrWhiteSpace(systemProfilerJson)) return "  (not read)";
        JsonElement root;
        try { root = JsonDocument.Parse(systemProfilerJson).RootElement; } catch { return "  (not read)"; }
        var sb = new StringBuilder();
        foreach (var section in new[] { "SPUSBHostDataType", "SPUSBDataType" })
            if (root.TryGetProperty(section, out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var item in arr.EnumerateArray()) Walk(item, 1, sb);
        return sb.Length == 0 ? "  (none found)" : sb.ToString().TrimEnd();
    }

    static void Walk(JsonElement e, int depth, StringBuilder sb)
    {
        if (e.ValueKind != JsonValueKind.Object) return;
        var name = UsbNameKeys.Select(k => Text(e, k)).FirstOrDefault(v => v != null);
        if (name != null)
        {
            var parts = new List<string>();
            foreach (var (keys, label) in UsbFields)
                if (keys.Select(k => Text(e, k)).FirstOrDefault(v => v != null) is { } v) parts.Add($"{label} {Pretty(v)}");
            sb.AppendLine(new string(' ', 2 * depth) + "- " + InputDeviceReport.RemoveOwner(name)
                + (parts.Count > 0 ? " (" + string.Join(", ", parts) + ")" : ""));
        }
        if (e.TryGetProperty("_items", out var items) && items.ValueKind == JsonValueKind.Array)
            foreach (var c in items.EnumerateArray()) Walk(c, depth + 1, sb);
    }

    internal static string LidState(string? ioreg)
    {
        if (string.IsNullOrWhiteSpace(ioreg)) return "unknown (no lid, or not read)";
        var m = Regex.Match(ioreg, "\"AppleClamshellState\"\\s*=\\s*(Yes|No)");
        if (!m.Success) return "unknown (no lid, or not read)";
        return m.Groups[1].Value == "Yes" ? "closed" : "open";
    }

    /// <summary>"proc 10:8:2" → "10 (8 performance, 2 efficiency)". V35 #348 (Digital Groceries' M1 Pro on macOS 27.2.1, 8 performance + 2
    /// efficiency cores, read "10 (0 performance, 8 efficiency)"): since macOS 26.3.1 Apple counts a third kind, "super" cores (the M5's
    /// fastest), and the value has four numbers, "proc 10:0:8:2" = total : super : performance : efficiency. Kinds with 0 cores are left out.</summary>
    internal static string Cores(string v)
    {
        var four = Regex.Match(v, @"^proc\s+(\d+):(\d+):(\d+):(\d+)");
        if (four.Success)
        {
            var parts = new[] { (four.Groups[2].Value, "super"), (four.Groups[3].Value, "performance"), (four.Groups[4].Value, "efficiency") }
                .Where(p => p.Item1 != "0").Select(p => $"{p.Item1} {p.Item2}");
            return $"{four.Groups[1].Value} ({string.Join(", ", parts)})";
        }
        var m = Regex.Match(v, @"^proc\s+(\d+):(\d+):(\d+)");
        return m.Success ? $"{m.Groups[1].Value} ({m.Groups[2].Value} performance, {m.Groups[3].Value} efficiency)" : v;
    }

    /// <summary>V35 #348: a screen System Information gives no name reads "spdisplays_display" (its internal placeholder); the report
    /// says "Screen with no name" instead.</summary>
    internal static string ScreenName(string? name) =>
        name == null || name.StartsWith("spdisplays_", StringComparison.Ordinal) ? "Screen with no name" : InputDeviceReport.RemoveOwner(name);

    static string? Text(JsonElement e, string key)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(key, out var v)) return null;
        var s = v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            JsonValueKind.True => "yes",
            JsonValueKind.False => "no",
            _ => null,
        };
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    /// <summary>"spdisplays_yes" → "yes", "spdisplays_internal" → "internal", "spdisplays_retina" → "retina".</summary>
    static string Pretty(string v) => Regex.Replace(v, "^sp[a-z]+_", "").Replace('_', ' ');
}
