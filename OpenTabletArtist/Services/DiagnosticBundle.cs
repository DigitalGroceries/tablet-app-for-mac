using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using OpenTabletArtist.Domain;

namespace OpenTabletArtist.Services;

/// <summary>
/// One-click diagnostic file (idea from MockTab by Cyzor, GPL-3; our own code): a zip with a summary,
/// the app and OpenTabletDriver logs, a settings snapshot and the devices seen. Tablet serial numbers
/// are removed and the home folder is written as "~", so it can be attached to a GitHub issue.
/// </summary>
public static class DiagnosticBundle
{
    public static string SuggestedFileName(DateTime now) => $"TabletApp-diagnostics-{now:yyyy-MM-dd-HHmm}.zip";

    public static string DefaultFolder()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Directory.Exists(desktop) ? desktop : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    /// <summary>Serial numbers removed and the home folder written as "~", as for summary.txt.</summary>
    public static string CleanText(string s)
    {
        var home = SettingsBundle.HomeDir();
        var t = SettingsBundle.RedactSerialText(s);
        return string.IsNullOrEmpty(home) ? t : SettingsBundle.ToPortablePath(t, home).Replace(home, "~", StringComparison.Ordinal);
    }

    /// <summary>Writes the zip into <paramref name="folder"/> and returns its full path. <paramref name="inputDevices"/> replaces
    /// the live mouse/keyboard listing (tests).</summary>
    public static string Create(string folder, IEnumerable<string> devices, IEnumerable<string> conflicts,
        string? daemonVersion, DateTime? now = null, Func<string>? inputDevices = null,
        Func<string>? permissions = null, Func<string>? eventTaps = null, Func<string>? tabletInterfaces = null,
        bool includeKeyOrder = false, Func<string>? macAndScreens = null, Func<string>? usbDevices = null)
    {
        var stamp = now ?? DateTime.Now;
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, SuggestedFileName(stamp));
        string Clean(string s) => CleanText(s);

        using (var fs = File.Create(path))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var sb = new StringBuilder();
            sb.AppendLine("Tablet App for Mac — diagnostic summary");
            sb.AppendLine($"Created: {stamp:yyyy-MM-dd HH:mm:ss zzz}");
            sb.AppendLine($"App version: {SettingsBundle.AppVersion}");
            sb.AppendLine($"OpenTabletDriver daemon: {daemonVersion ?? "not connected"}");
            sb.AppendLine($"System: {MacVersion()} ({RuntimeInformation.OSArchitecture}), .NET {Environment.Version}");
            sb.AppendLine($"Language: {Localizer.Preference} → {Localizer.ResolvedCode}");
            sb.AppendLine();
            // TASKS #336 (Digital Groceries 14 Dec 2026): the Mac model and every screen with its size and place.
            sb.AppendLine("Mac and screens:");
            sb.AppendLine((macAndScreens ?? HardwareReport.CollectMacAndScreens)());
            sb.AppendLine();
            sb.AppendLine("Tablets:");
            var dev = devices.ToList();
            if (dev.Count == 0) sb.AppendLine("  (none connected)");
            foreach (var d in dev) sb.AppendLine("  " + d);
            sb.AppendLine();
            sb.AppendLine("Other tablet drivers found:");
            var con = conflicts.ToList();
            if (con.Count == 0) sb.AppendLine("  (none)");
            foreach (var c in con) sb.AppendLine("  " + c);
            sb.AppendLine();
            sb.AppendLine("Tablet connections (HID interfaces) and which ones the driver opened:");
            sb.AppendLine((tabletInterfaces ?? TabletInterfaceReport.Collect)());
            sb.AppendLine();
            sb.AppendLine("Mice, trackpads and keyboards:");
            sb.AppendLine((inputDevices ?? InputDeviceReport.Collect)());
            sb.AppendLine();
            sb.AppendLine("USB devices:");
            sb.AppendLine((usbDevices ?? HardwareReport.CollectUsb)());
            sb.AppendLine();
            // V36 item 24 step 3: does this pen send tilt and barrel rotation?
            sb.AppendLine("Pen tilt and rotation:");
            sb.AppendLine(PenOrientationLog.Text());
            sb.AppendLine();
            sb.AppendLine("Permissions:");
            sb.AppendLine((permissions ?? SystemInputReport.CollectPermissions)());
            sb.AppendLine();
            sb.AppendLine("Programs that see mouse and keyboard events (event taps):");
            sb.AppendLine((eventTaps ?? (() => SystemInputReport.CollectEventTaps(DriverProcessFinder.FindAll().FirstOrDefault(p => p.State != DriverProcessState.Closing)?.Pid)))());
            sb.AppendLine();
            sb.AppendLine("Serial numbers, hardware and machine IDs, Bluetooth addresses and your user name are not in this file.");
            Add(zip, "summary.txt", Clean(sb.ToString()));

            AddFile(zip, "logs/app.log", AppLog.LogFilePath, Clean);
            AddFile(zip, "logs/app.log.1", AppLog.LogFilePath + ".1", Clean);
            var otdLogs = Path.Combine(SettingsBundle.OtdDataDir(), "Logs");
            if (Directory.Exists(otdLogs))
                foreach (var f in Directory.EnumerateFiles(otdLogs).OrderByDescending(File.GetLastWriteTimeUtc).Take(5))
                    AddFile(zip, "logs/otd/" + Path.GetFileName(f), f, Clean);

            // Settings snapshot: the same portable export (serials removed, home as "~").
            // TASKS #212 part 7: where the keys sit on the user's tablet ("Set up my buttons") goes into a report only
            // when the user ticked it (off by default). Without the tick it is taken out of the settings snapshot too.
            foreach (var (name, text) in SettingsBundle.Collect(portable: true))
                Add(zip, "settings/" + name, Clean(name == "app-settings.json" && !includeKeyOrder ? WithoutKeyOrder(text) : text));
            if (includeKeyOrder && KeyOrderText() is { Length: > 0 } order) Add(zip, "key-order.txt", Clean(order));
        }
        return path;
    }

    /// <summary>The app's settings without the saved key orders (the entries "KeyOrder:{tablet}").</summary>
    internal static string WithoutKeyOrder(string appSettingsJson)
    {
        try
        {
            if (Newtonsoft.Json.Linq.JToken.Parse(appSettingsJson) is not Newtonsoft.Json.Linq.JObject o) return appSettingsJson;
            foreach (var p in o.Properties().Where(p => p.Name.StartsWith(KeyOrderPrefix, StringComparison.Ordinal)).ToList()) p.Remove();
            return o.ToString(Newtonsoft.Json.Formatting.Indented);
        }
        catch (Newtonsoft.Json.JsonException)
        {
            // V32 (TASKS #257 b2): a damaged settings file still goes into the report, but without its key-order lines
            // (before, it went in unchanged, key orders included, though the user had not ticked the box)
            var kept = appSettingsJson.Replace("\r", "").Split('\n').Where(l => !l.Contains("\"" + KeyOrderPrefix, StringComparison.Ordinal));
            return string.Join("\n", kept);
        }
    }

    const string KeyOrderPrefix = "KeyOrder:";

    /// <summary>True when "Set up my buttons" has saved the key order of at least one tablet model.</summary>
    public static bool HasKeyOrder() => AppSettings.Keys(KeyOrderPrefix).Any(k => KeyOrderMap.TryParse(AppSettings.Get(k)) is { HasAny: true });

    /// <summary>key-order.txt: one block per tablet model, readable by a person - the driver's key numbers (from 1) in the
    /// order the keys sit, the groups, whether the tablet was turned round, and what the ring / strip / touch checks said.
    /// Only the tablet's model name and numbers: nothing about the user.</summary>
    public static string KeyOrderText(IEnumerable<(string Tablet, KeyOrderMap Map)>? maps = null)
    {
        maps ??= AppSettings.Keys(KeyOrderPrefix)
            .Select(k => (Tablet: k[KeyOrderPrefix.Length..], Map: KeyOrderMap.TryParse(AppSettings.Get(k))))
            .Where(x => x.Map is { HasAny: true }).Select(x => (x.Tablet, x.Map!));
        var sb = new StringBuilder();
        foreach (var (tablet, map) in maps.OrderBy(x => x.Tablet, StringComparer.Ordinal))
        {
            if (sb.Length == 0)
                sb.AppendLine("Where the ExpressKeys sit, as the user pressed them in \"Set up my buttons\" (driver key numbers, counted from 1; - = not pressed):");
            sb.AppendLine();
            sb.AppendLine(tablet);
            sb.AppendLine("  Keys in the order they sit: " + string.Join(", ", map.Keys.Select(k => k >= 0 ? (k + 1).ToString() : "-")));
            if (map.Groups.Count > 1) sb.AppendLine("  Groups: " + string.Join(" + ", map.Groups));
            sb.AppendLine("  Tablet turned round when mapped: " + (map.Flipped ? "yes" : "no"));
            foreach (var c in map.Controls) sb.AppendLine("  Check: " + c.ToJson().ToString(Newtonsoft.Json.Formatting.None));
        }
        return sb.ToString();
    }

    /// <summary>Adds user-picked screenshots (images only, max 10, 15 MB each) to an existing zip under screenshots/.
    /// Returns how many were added.</summary>
    public static int AddScreenshots(string zipPath, IEnumerable<string> images)
    {
        var ok = new[] { ".png", ".jpg", ".jpeg", ".heic", ".gif", ".tiff", ".webp" };
        int n = 0;
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Update);
        foreach (var img in images.Take(10))
        {
            try
            {
                if (!File.Exists(img) || !ok.Contains(Path.GetExtension(img).ToLowerInvariant())) continue;
                if (new FileInfo(img).Length > 15_000_000) continue;
                var name = "screenshots/" + (n + 1) + "-" + Path.GetFileName(img);
                zip.CreateEntryFromFile(img, name, CompressionLevel.Optimal);
                n++;
            }
            catch (Exception ex) { AppLog.Debug($"Diagnostics: couldn't add screenshot {img}", ex); }
        }
        return n;
    }

    public const string IssueRepo = "DigitalGroceries/tablet-app-for-mac";

    /// <summary>Pre-filled "new issue" page for the report (no token in the app: the user's browser posts it).</summary>
    public static string IssueUrl(string zipName, string? daemonVersion, IEnumerable<string> devices)
    {
        var body = new StringBuilder();
        body.AppendLine("Diagnostic report sent from the Tablet App.");
        body.AppendLine();
        body.AppendLine($"- App version: {SettingsBundle.AppVersion}");
        body.AppendLine($"- Driver: {daemonVersion ?? "not connected"}");
        foreach (var d in devices) body.AppendLine($"- Tablet: {SettingsBundle.RedactSerialText(d)}");
        body.AppendLine();
        body.AppendLine($"**Please drag `{zipName}` (now shown in Finder) into this box, then press Create.**");
        body.AppendLine();
        body.AppendLine("What happened (optional):");
        return $"https://github.com/{IssueRepo}/issues/new?labels=diagnostic&title="
            + Uri.EscapeDataString("Diagnostic from user — " + SettingsBundle.AppVersion)
            + "&body=" + Uri.EscapeDataString(body.ToString());
    }

    /// <summary>Writes (or replaces) one text entry in an existing zip, e.g. the user's own words as report.txt.</summary>
    public static void AddText(string zipPath, string name, string text)
    {
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Update);
        zip.GetEntry(name)?.Delete();
        Add(zip, name, text);
    }

    /// <summary>How much of the user's text goes into the issue page itself. The whole text is always in
    /// report.txt; a long text would make the "new issue" link too long for the browser.</summary>
    public const int MaxIssueText = 1500;

    /// <summary>Version 22 BETA 3 (owner's request, 2 Nov 2026): the report from the app window, the pen menu and the app menu.
    /// A pre-filled "new issue" page: the user's text, the kind (problem or recommendation) and the versions.
    /// No token in the app: the user's own browser posts it.</summary>
    public static string ReportIssueUrl(string zipName, bool recommendation, string? text, string? daemonVersion,
        IEnumerable<string> devices)
    {
        var (title, words) = ReportTitle(recommendation, text);
        var body = new StringBuilder();
        body.AppendLine($"**Please drag `{zipName}` (now shown in Finder) into this box, then press Create.**");
        body.AppendLine();
        body.AppendLine(recommendation ? "### Recommendation" : "### Problem");
        AppendWords(body, words, MaxIssueText);
        body.AppendLine();
        body.AppendLine("### Sent from the app");
        AppendVersions(body, daemonVersion, devices);
        return $"https://github.com/{IssueRepo}/issues/new?labels=" + (recommendation ? "enhancement" : "bug")
            + "&title=" + Uri.EscapeDataString(title)
            + "&body=" + Uri.EscapeDataString(body.ToString());
    }

    /// <summary>Version 24: Digital Groceries' Dropbox file request for reports sent without a GitHub account
    /// (folder "/Tablet App for Mac - send a report"). The page itself asks for name and email.</summary>
    public const string ReportUploadUrl = "https://www.dropbox.com/request/9k5b0u782t79plarauv9";

    /// <summary>The public feedback address (Digital Groceries 27 Oct 2026). Version 24 sends file reports through <see cref="ReportUploadUrl"/>;
    /// V30 #200 A6 (Digital Groceries 23 Nov 17:42): the report window shows this address only after "The page doesn't open?".</summary>
    public static string FeedbackEmail => string.Join("@", "organicmachine", "protonmail.com");

    static (string Title, string Words) ReportTitle(bool recommendation, string? text)
    {
        var words = (text ?? "").Trim();
        var firstLine = words.Split('\n', 2)[0].Trim();
        if (firstLine.Length > 70) firstLine = firstLine[..70].TrimEnd() + "…";
        var kind = recommendation ? "Recommendation" : "Problem";
        return (firstLine.Length > 0 ? $"{kind}: {firstLine}" : $"{kind} from the app — {SettingsBundle.AppVersion}", words);
    }

    static void AppendWords(StringBuilder body, string words, int max)
    {
        if (words.Length == 0) body.AppendLine("(no text)");
        else if (words.Length <= max) body.AppendLine(words);
        else
        {
            body.AppendLine(words[..max].TrimEnd() + "…");
            body.AppendLine();
            body.AppendLine("(The full text is in report.txt in the file.)");
        }
    }

    static void AppendVersions(StringBuilder body, string? daemonVersion, IEnumerable<string> devices)
    {
        body.AppendLine($"- App version: {SettingsBundle.AppVersion}");
        body.AppendLine($"- Driver: {daemonVersion ?? "not connected"}");
        foreach (var d in devices) body.AppendLine($"- Tablet: {SettingsBundle.RedactSerialText(d)}");
    }

    const long MaxLogBytes = 5_000_000;

    static void AddFile(ZipArchive zip, string name, string path, Func<string, string> clean)
    {
        try
        {
            if (!File.Exists(path)) return;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length > MaxLogBytes) fs.Seek(-MaxLogBytes, SeekOrigin.End);   // keep the newest part
            using var r = new StreamReader(fs);
            Add(zip, name, clean(r.ReadToEnd()));
        }
        catch (Exception ex) { AppLog.Debug($"Diagnostics: couldn't add {name}", ex); }
    }

    static void Add(ZipArchive zip, string name, string text)
    {
        var e = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
        w.Write(text);
    }

    static string MacVersion()
    {
        if (!OperatingSystem.IsMacOS()) return RuntimeInformation.OSDescription;
        try
        {
            var psi = new ProcessStartInfo("/usr/bin/sw_vers", "-productVersion") { RedirectStandardOutput = true, UseShellExecute = false };
            using var p = Process.Start(psi)!;
            var v = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit(2000);
            return "macOS " + v;
        }
        catch { return RuntimeInformation.OSDescription; }
    }
}
