using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.ViewModels;

/// <summary>One line of the import preview as shown in the window.</summary>
public sealed record SettingsChangeRow(string Text, bool IsChange);

/// <summary>An automatic backup the user can bring back.</summary>
public sealed record AutoBackupRow(string Path, string Label);

/// <summary>
/// Settings › System › Backup: export all settings to one file, import one (preview first, then apply),
/// and the automatic backups made on each new version. All messages show in this page, never a popup.
/// </summary>
public partial class BackupViewModel : ObservableObject
{
    private readonly Func<string?> _tabletName;
    private readonly Func<Task>? _reloadDriver;
    private readonly Func<Task<bool>>? _resolveUnsaved;
    private SettingsBundle.Bundle? _pending;

    /// <summary>Tests: stands in for <see cref="SettingsBundle.Apply"/> (returns the safety backup path).</summary>
    internal Func<SettingsBundle.Bundle, string>? ApplyOverride { get; set; }
    /// <summary>Tests: the import waiting for Apply.</summary>
    internal SettingsBundle.Bundle? Pending { get => _pending; set => _pending = value; }

    /// <param name="resolveUnsaved">Item 15 (#26): asks about unsaved driver edits BEFORE the import is written,
    /// and leaves none behind (saved or thrown away). False = the user cancelled, so nothing is imported.</param>
    public BackupViewModel(Func<string?>? tabletName = null, Func<Task>? reloadDriver = null,
        Func<Task<bool>>? resolveUnsaved = null)
    {
        _tabletName = tabletName ?? (() => null);
        _reloadDriver = reloadDriver;
        _resolveUnsaved = resolveUnsaved;
        RefreshAutoBackups();
        ShowImportNotice();
        // V35 #357 (test build 2, Digital Groceries 17 Dec 2026, screenshot 16.46.49): after a language change the backup card stayed
        // in the old language (section, buttons, Automatic backups, Preview…). Every label is read again.
        Localizer.LanguageChanged += () => OnPropertyChanged(string.Empty);
    }

    // ── V33 #285 (Digital Groceries 2 Dec 2026: "make these settings files to be applied by default with no need of clicking an extra apply
    //    button when the settings file is imported"): Import… and opening a file from Finder apply it at once (the automatic backup is made
    //    first, as always), then the app restarts itself to finish. The automatic backups' Preview… still shows the changes first. ──

    /// <summary>App-settings key for the note shown after the restart ("backup." keys are this Mac's own: never exported or imported).</summary>
    internal const string LastImportKey = "backup.lastImport";

    /// <summary>Tests: stands in for <see cref="AppRelaunch.Request"/>.</summary>
    internal Func<bool>? RestartOverride { get; set; }

    /// <summary>Read <paramref name="path"/> and apply it at once. Nothing to change = says so and changes nothing.</summary>
    /// <summary>V33 #308: asks "Use the settings of (file's tablet) for your (chosen tablet)?" (set by the shell); true = yes.</summary>
    /// <summary>true = use them, false = import as it is, null = the question was closed (x / Escape): cancel the import (V35 #349).</summary>
    public Func<string, string, Task<bool?>>? AskUseSimilar { get; set; }

    /// <summary>V33 #308, build 9 fix (Digital Groceries 3 Dec 2026: "Importing settings file still doesnt work on the Agent Ks model and does
    /// the same as before"): the tablet the app is showing (Home's yellow name, the Tablet page), which may be a tablet that isn't plugged
    /// in. Build 9 asked the driver's active tablet, which is always a connected one, so with only his PTK-440 plugged in the question
    /// never came for Agent K's PTH-460. Set by the shell; null = the active tablet.</summary>
    public Func<string?>? ChosenTablet { get; set; }

    /// <summary>V33 #308: the file has a tablet with the same buttons and ring as the chosen one: offer to use its setup for it.</summary>
    /// <returns>false when the user closed the question (x or Escape): the import is cancelled and nothing changes (V35 #349).</returns>
    internal async Task<bool> OfferSimilarAsync()
    {
        if (_pending == null || AskUseSimilar == null) return true;
        var target = ChosenTablet?.Invoke() ?? _tabletName();
        if (string.IsNullOrEmpty(target)) return true;
        var source = SettingsBundle.SimilarTabletIn(_pending, target);
        AppLog.Info(source == null
            ? $"Import: no tablet in the file with the same buttons and ring as {target}, or none needed (#308)."
            : $"Import: {source} in the file has the same buttons and ring as {target}; asking (#308).");
        if (source == null) return true;
        var answer = await AskUseSimilar(source, target);
        if (answer == null)
        {
            // V35 #349 (Digital Groceries 16 Dec 2026): closing the question imported the file. Closing now means "don't import".
            AppLog.Info("Import: the question was closed (x or Escape): import cancelled, nothing changed (#349).");
            _pending = null;
            HasPreview = false;
            PreviewHasChanges = false;
            Say(L("backup.import.cancelled", "Import cancelled. Nothing was changed."));
            return false;
        }
        if (answer == false)
        {
            AppLog.Info($"Import: \"No, import as it is\" chosen: {target} keeps its own buttons (#349 log).");
            return true;
        }
        _pending = SettingsBundle.Retarget(_pending, source, target);
        PreviewHasChanges = SettingsBundle.Preview(_pending).HasChanges;
        AppLog.Info($"Import: {source}'s button setup from the file is used for {target} too (#308).");
        return true;
    }

    public async Task ImportFileAsync(string path)
    {
        PreviewFile(path);
        if (_pending == null) return;                 // the file couldn't be read; PreviewFile said why
        // V34 #316 (Digital Groceries' build 12 test, 4 Dec 2026: "It opened my tablet again"): the tablet to come back on is read NOW,
        // before anything is applied. Build 12 read it after the apply, when the driver stop had already moved the Tablet page to the
        // plugged-in tablet (log 4 Dec 21:03: the question was for the PTH-460, the restart note said PTK-440).
        var chosen = ChosenTablet?.Invoke() ?? _tabletName();
        if (!await OfferSimilarAsync()) return;   // V35 #349: closed = cancelled
        if (!PreviewHasChanges)
        {
            _pending = null;
            HasPreview = false;
            Say(L("backup.import.same", "This file matches your current settings. Nothing was changed."));
            return;
        }
        var file = Path.GetFileName(path);
        var safety = await ApplyPendingAsync();
        if (safety == null) return;                   // cancelled or failed; already said
        FinishImport(file, safety, chosen);
    }

    /// <summary>After the restart: say once which file was imported and where the previous settings are.</summary>
    internal void ShowImportNotice()
    {
        string? raw;
        try { raw = AppSettings.Get(LastImportKey); } catch { return; }
        if (string.IsNullOrWhiteSpace(raw)) return;
        try
        {
            var parts = Newtonsoft.Json.JsonConvert.DeserializeObject<string[]>(raw);
            if (parts is { Length: 2 })
                Say(Localizer.Te("backup.import.notice", "Settings from {file} were imported. Your previous settings are kept under Automatic backups ({backup}).")
                    .Replace("{file}", parts[0]).Replace("{backup}", parts[1]));
        }
        catch (Exception ex) { AppLog.Warn("Couldn't read the import note.", ex); }
        try { AppSettings.Remove(LastImportKey); } catch { }
    }

    /// <summary>The diagnostic-file card shown under the backup (set by the shell).</summary>
    public DiagnosticsViewModel? Diagnostics { get; set; }

    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _statusIsError;
    [ObservableProperty] private bool _hasPreview;
    [ObservableProperty] private string _previewTitle = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    private IReadOnlyList<SettingsChangeRow> _previewRows = Array.Empty<SettingsChangeRow>();
    /// <summary>V35 #351 (Digital Groceries 17 Dec 08:42: "It shows lots of lines of data that can not be exported or even selected and
    /// copied"): the same lines as one text, so they can be selected across lines and copied.</summary>
    public string PreviewText => string.Join("\n", PreviewRows.Select(r => r.Text));
    [ObservableProperty] private bool _previewHasChanges;
    [ObservableProperty] private IReadOnlyList<AutoBackupRow> _autoBackups = Array.Empty<AutoBackupRow>();
    public bool HasStatus => !string.IsNullOrEmpty(Status);
    partial void OnStatusChanged(string value) => OnPropertyChanged(nameof(HasStatus));
    public bool HasAutoBackups => AutoBackups.Count > 0;
    partial void OnAutoBackupsChanged(IReadOnlyList<AutoBackupRow> value) => OnPropertyChanged(nameof(HasAutoBackups));

    // ---- labels (Localizer, English fallback)
    public string SectionTitle => L("backup.section", "Settings backup");
    public string Description => L("backup.description",
        "Save all your settings to one file: tablets, pens, presets, applications, calibration and app settings. " +
        "You can email the file to someone else, or keep it safe for a new Mac. Serial numbers are left out.");
    public string ExportLabel => L("backup.export", "Export settings…");
    public string ImportLabel => L("backup.import", "Import settings…");
    public string ApplyLabel => L("backup.apply", "Apply these settings");
    public string CancelLabel => L("app.cancel", "Cancel");
    public string CopyAllLabel => L("backup.copy_all", "Copy all");   // V35 #351
    public string AutoTitle => L("backup.auto.title", "Automatic backups");
    public string AutoDescription => L("backup.auto.description",
        "A backup is made when a new version starts for the first time, and before every import. The last 5 are kept.");
    public string RestoreLabel => L("backup.auto.restore", "Preview…");
    public string ShowFolderLabel => L("backup.auto.folder", "Show in Finder");
    public string ExportDialogTitle => L("backup.export.dialog", "Export settings");
    public string ImportDialogTitle => L("backup.import.dialog", "Import settings");

    static string L(string key, string en) => Localizer.Te(key, en);

    public string SuggestedFileName => SettingsBundle.SuggestedFileName(_tabletName(), DateTime.Now);

    public void RefreshAutoBackups() =>
        AutoBackups = SettingsBundle.AutoBackups()
            .Select(p => new AutoBackupRow(p, Path.GetFileNameWithoutExtension(p)["auto-".Length..]))
            .ToList();

    void Say(string text, bool error = false) { StatusIsError = error; Status = text; }

    /// <summary>V33 #307: a file that isn't a settings file was dropped on the window; nothing is changed.</summary>
    public void NotASettingsFile(string path) =>
        Say(Localizer.Te("backup.import.not_settings", "\"{file}\" isn't a settings file, so nothing was changed. Drop a .{ext} file to import it.")
            .Replace("{file}", Path.GetFileName(path)).Replace("{ext}", SettingsBundle.Extension), true);

    /// <summary>Called by the view after the save dialog.</summary>
    public void ExportTo(string path)
    {
        try
        {
            SettingsBundle.Export(path, portable: true);
            Say(Localizer.Te("backup.export.done", "Settings saved to {path}").Replace("{path}", path));
            ActionConfirmation.Show("confirm.settings_exported", "Settings exported");
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings export failed.", ex);
            Say(Localizer.Te("backup.export.failed", "Couldn't save the settings: {error}").Replace("{error}", ex.Message), true);
        }
    }

    /// <summary>Called by the view after the open dialog: reads the file and shows what would change.</summary>
    public void PreviewFile(string path)
    {
        try
        {
            var b = SettingsBundle.Read(path);
            var p = SettingsBundle.Preview(b);
            _pending = b;
            _pendingPath = path;   // V35 #352
            PreviewTitle = Localizer.Te("backup.preview.title", "{file} — made by version {version} on {date}")
                .Replace("{file}", Path.GetFileName(path))
                .Replace("{version}", p.SourceVersion)
                .Replace("{date}", p.Created == default ? "?" : p.Created.ToString("d MMM yyyy HH:mm"));
            PreviewRows = p.Changes
                .OrderBy(c => c.Kind == "same").ThenBy(c => c.Area).ThenBy(c => c.Item)
                .Select(c => new SettingsChangeRow(RowText(c), c.Kind != "same"))
                .ToList();
            PreviewHasChanges = p.HasChanges;
            HasPreview = true;
            Say(p.HasChanges
                ? L("backup.preview.check", "Check the changes below, then choose Apply.")
                : L("backup.preview.nothing", "This file matches your current settings. Nothing would change."));
        }
        catch (Exception ex)
        {
            _pending = null;
            HasPreview = false;
            Say(Localizer.Te("backup.import.failed", "Couldn't read this file: {error}").Replace("{error}", ex.Message), true);
        }
    }

    static string KindText(string kind) => kind switch
    {
        "new" => L("backup.kind.new", "New"),
        "changed" => L("backup.kind.changed", "Changed"),
        "removed" => L("backup.kind.removed", "Removed"),
        _ => L("backup.kind.same", "Same"),
    };

    /// <summary>"Changed  Wacom PTK-440 - Touch Ring modes (#2, com.adobe.Photoshop)"; presets, configs and
    /// plain app settings keep "Changed  Preset: name".</summary>
    internal static string RowText(SettingsChange c)
    {
        var kind = KindText(c.Kind);
        if (c.Area is "preset" or "config" or "pref" or "driver")
            return $"{kind}  {AreaText(c.Area)}: {c.Item}";
        var text = $"{kind}  {c.Item} - {AreaText(c.Area)}";
        return c.Detail == null ? text : $"{text} ({c.Detail})";
    }

    static string AreaText(string area) => area switch
    {
        "tablet" => L("backup.area.tablet.driver", "Driver settings (buttons, mapping, filters)"),
        "pen" => L("backup.area.pen.settings", "Pen settings"),
        "mainpen" => L("backup.area.mainpen", "Main pen"),
        "app" => L("backup.area.app.settings", "Per-application settings"),
        "appbuttons" => L("backup.area.appbuttons", "Per-application buttons"),
        "ring" => L("backup.area.ring.modes", "Touch Ring modes"),
        "ringbackup" => L("backup.area.ringbackup", "Touch Ring modes (saved copy)"),
        "preset" => L("backup.area.preset", "Preset"),
        "driver" => L("backup.area.driver", "Driver setting"),
        "config" => L("backup.area.config", "Tablet configuration"),
        _ => L("backup.area.pref", "App setting"),
    };

    private string? _pendingPath;

    /// <summary>"Apply these settings" under a preview (an automatic backup or a dropped file). V35 #352 (Digital Groceries 17 Dec 08:47-08:55:
    /// after applying an automatic backup the app did not restart, so the Application row kept the old list until he quit and reopened
    /// it; "That restart should have been automatic"): it finishes the same way as Import…: back on the same tablet, and the app
    /// restarts itself.</summary>
    [RelayCommand]
    private async Task ApplyImport()
    {
        var chosen = ChosenTablet?.Invoke() ?? _tabletName();
        var file = Path.GetFileName(_pendingPath ?? "");
        var safety = await ApplyPendingAsync();
        if (safety == null) return;
        FinishImport(file, safety, chosen);
    }

    private void FinishImport(string file, string safety, string? chosen)
    {
        var backup = Path.GetFileName(safety);
        try { AppSettings.Set(LastImportKey, Newtonsoft.Json.JsonConvert.SerializeObject(new[] { file, backup })); }
        catch (Exception ex) { AppLog.Warn("Couldn't keep the import note.", ex); }
        ReopenTablet.Note(chosen);   // build 12 / V34 #316: the app comes back on the tablet that was chosen when the import began
        var restarting = RestartOverride != null ? RestartOverride() : AppRelaunch.Request();
        AppLog.Info($"Import of {file} finished; the app {(restarting ? "restarts now" : "asks to be reopened")} (#352).");
        Say((restarting
                ? Localizer.Te("backup.import.done_restart", "Settings from {file} are in use. The app restarts now to finish. Your previous settings were backed up first ({backup}).")
                : Localizer.Te("backup.import.done_reopen", "Settings from {file} are in use. Quit and reopen the app to finish. Your previous settings were backed up first ({backup})."))
            .Replace("{file}", file).Replace("{backup}", backup));
    }

    /// <summary>Apply the file waiting in <see cref="Pending"/>. Returns the safety backup's path, or null when nothing was imported.</summary>
    private async Task<string?> ApplyPendingAsync()
    {
        if (_pending == null) return null;
        // Item 15 (#26): unsaved edits are dealt with first. Otherwise the restart below asks about them after
        // the import was written, and Save put the old settings back over the imported ones.
        if (_resolveUnsaved != null && !await _resolveUnsaved())
        {
            Say(L("backup.import.cancelled", "Import cancelled. Nothing was changed."));
            return null;
        }
        try
        {
            var safety = ApplyOverride != null ? ApplyOverride(_pending) : SettingsBundle.Apply(_pending);
            _pending = null;
            HasPreview = false;
            RefreshAutoBackups();
            if (_reloadDriver != null) await _reloadDriver();
            Say(Localizer.Te("backup.import.done",
                "Settings imported. Your previous settings were backed up first ({file}). Quit and reopen the app to finish.")
                .Replace("{file}", Path.GetFileName(safety)));
            ActionConfirmation.Show("confirm.settings_imported", "Settings imported");
            return safety;
        }
        catch (IOException ex)
        {
            // Item 20 (#26): the file was fine; saving it wasn't. Say so, never "imported".
            AppLog.Warn("Settings import failed.", ex);
            Say(Localizer.Te("backup.import.write_failed",
                "The import didn't finish: {error} Your settings may be only partly restored. Try again, or use the automatic backup made just before.")
                .Replace("{error}", ex.Message), true);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings import failed.", ex);
            Say(Localizer.Te("backup.import.failed", "Couldn't read this file: {error}").Replace("{error}", ex.Message), true);
        }
        return null;
    }

    [RelayCommand]
    private void CancelImport()
    {
        _pending = null;
        HasPreview = false;
        Say("");
    }

    [RelayCommand]
    private void PreviewAutoBackup(AutoBackupRow? row)
    {
        if (row != null) PreviewFile(row.Path);
    }

    [RelayCommand]
    private void ShowBackupsFolder()
    {
        try
        {
            Directory.CreateDirectory(SettingsBundle.BackupsDir);
            PlatformShell.RevealInFileManager(SettingsBundle.BackupsDir);
        }
        catch (Exception ex) { Say(ex.Message, true); }
    }
}
