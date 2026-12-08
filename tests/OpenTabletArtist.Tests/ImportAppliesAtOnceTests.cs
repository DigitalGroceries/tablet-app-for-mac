using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 #285 (Digital Groceries 2 Dec 2026: "make these settings files to be applied by default with no need of clicking an extra
/// apply button when the settings file is imported"): Import… and a file opened from Finder are applied at once, then the app restarts.</summary>
[Collection("AppSettings")]
public class ImportAppliesAtOnceTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("ota-import-now").FullName;
    readonly Func<string> _a = SettingsBundle.AppDataDir, _o = SettingsBundle.OtdDataDir;

    public ImportAppliesAtOnceTests()
    {
        Directory.CreateDirectory(Path.Combine(_tmp, "app")); Directory.CreateDirectory(Path.Combine(_tmp, "otd"));
        SettingsBundle.AppDataDir = () => Path.Combine(_tmp, "app"); SettingsBundle.OtdDataDir = () => Path.Combine(_tmp, "otd");
    }

    public void Dispose()
    {
        SettingsBundle.AppDataDir = _a; SettingsBundle.OtdDataDir = _o;
        AppSettings.Remove(BackupViewModel.LastImportKey);
        try { Directory.Delete(_tmp, true); } catch { }
    }

    string File(string key)
    {
        var path = Path.Combine(_tmp, "Logic.tabletsettings");
        using var z = ZipFile.Open(path, ZipArchiveMode.Create);
        void Add(string name, string text) { using var w = new StreamWriter(z.CreateEntry(name).Open()); w.Write(text); }
        Add("manifest.json", "{\"format\":1,\"app\":\"Tablet App for Mac\",\"appVersion\":\"33-test\",\"created\":\"2026-12-02T18:52:48Z\"}");
        Add("app-settings.json", $"{{\"{key}\":\"1\"}}");
        return path;
    }

    [Fact]
    public async Task ImportingAFile_AppliesItAtOnce_ThenRestarts_AndSaysSoAfterTheRestart()
    {
        bool applied = false, restarted = false;
        var vm = new BackupViewModel(null)
        {
            ApplyOverride = _ => { applied = true; return "/tmp/auto-2026-12-02-before-import.zip"; },
            RestartOverride = () => { restarted = true; return true; },
        };
        await vm.ImportFileAsync(File("TestImportNow:" + Guid.NewGuid().ToString("N")));

        Assert.True(applied);                         // no Apply button to press
        Assert.True(restarted);
        Assert.False(vm.HasPreview);
        Assert.Contains("Logic.tabletsettings", vm.Status);
        Assert.Contains("restarts now", vm.Status);
        Assert.Contains("auto-2026-12-02-before-import.zip", vm.Status);

        var after = new BackupViewModel(null);        // the app after its restart
        Assert.Contains("were imported", after.Status);
        Assert.Contains("Logic.tabletsettings", after.Status);
        Assert.True(string.IsNullOrEmpty(AppSettings.Get(BackupViewModel.LastImportKey)));   // said once
        Assert.True(string.IsNullOrEmpty(new BackupViewModel(null).Status));
    }

    /// <summary>V34 #316 (Digital Groceries' build 12 test, 4 Dec 2026: "It opened my tablet again"): the tablet to come back on after
    /// the restart is the one chosen when the import began, even when applying the file moves the Tablet page to another tablet.</summary>
    [Fact]
    public async Task TheRestartComesBackOnTheTabletChosenWhenTheImportBegan()
    {
        AppSettings.Remove(ReopenTablet.Key);
        string shown = "Wacom PTH-460";
        var vm = new BackupViewModel(null)
        {
            ChosenTablet = () => shown,
            ApplyOverride = _ => { shown = "Wacom PTK-440"; return "/tmp/x.zip"; },   // the driver stop moves the page
            RestartOverride = () => true,
        };
        try
        {
            await vm.ImportFileAsync(File("TestImportNow:" + Guid.NewGuid().ToString("N")));
            Assert.Equal("Wacom PTH-460", ReopenTablet.Take(new[] { "Wacom PTK-440", "Wacom PTH-460" }));
        }
        finally { AppSettings.Remove(ReopenTablet.Key); }
    }

    [Fact]
    public async Task WithoutARestart_ItAsksToQuitAndReopen()
    {
        var vm = new BackupViewModel(null) { ApplyOverride = _ => "/tmp/x.zip", RestartOverride = () => false };
        await vm.ImportFileAsync(File("TestImportNow:" + Guid.NewGuid().ToString("N")));
        Assert.Contains("Quit and reopen", vm.Status);
    }

    [Fact]
    public async Task CancellingUnsavedEdits_ImportsNothing_AndDoesNotRestart()
    {
        bool applied = false, restarted = false;
        var vm = new BackupViewModel(null, resolveUnsaved: () => Task.FromResult(false))
        {
            ApplyOverride = _ => { applied = true; return "x"; },
            RestartOverride = () => { restarted = true; return true; },
        };
        await vm.ImportFileAsync(File("TestImportNow:" + Guid.NewGuid().ToString("N")));
        Assert.False(applied);
        Assert.False(restarted);
        Assert.True(string.IsNullOrEmpty(AppSettings.Get(BackupViewModel.LastImportKey)));
    }

    [Fact]
    public async Task ABrokenFile_ChangesNothing()
    {
        var bad = Path.Combine(_tmp, "bad.tabletsettings");
        System.IO.File.WriteAllText(bad, "not a zip");
        bool applied = false;
        var vm = new BackupViewModel(null) { ApplyOverride = _ => { applied = true; return "x"; }, RestartOverride = () => true };
        await vm.ImportFileAsync(bad);
        Assert.False(applied);
        Assert.True(vm.StatusIsError);
    }
}
