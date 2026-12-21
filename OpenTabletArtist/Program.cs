// Working on this code? Read AGENTS.md (repository root) first.
using Avalonia;
using OpenTabletArtist.Services;

namespace OpenTabletArtist;

class Program
{
    /// <summary>Single-instance guard (#191); App reads this to listen for second-instance activation.</summary>
    public static SingleInstance Instance { get; } = new();

    /// <summary>Tray-only launch from the Windows Run key (#381).</summary>
    public static bool LaunchInBackground { get; private set; }

    /// <summary>Argument that runs the packaged-bundle check and exits, without starting the UI (#741).</summary>
    public const string VerifyBundleArgument = "--verify-bundle";

    [STAThread]
    public static void Main(string[] args)
    {
        // #142: a surprise error used to close the app and leave nothing in app.log.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                AppLog.Error("Unhandled exception. The app is closing. " + ex);
        };

        // Runs before the single-instance guard and before any Avalonia setup: this is a check the
        // release workflow runs against the packaged output, and it must not depend on — or interfere
        // with — a copy of the app the developer happens to have open.
        //
        // The report goes to a file rather than stdout because this is a WinExe: on Windows it has no
        // console attached, so anything written to Console would vanish in CI.
        if (args.Contains(VerifyBundleArgument, StringComparer.OrdinalIgnoreCase))
        {
            Environment.Exit(RunBundleVerification(args));
            return;
        }

        // #143, V36 item 26: a fresh copy reports the permissions in its exit code and quits (macOS keeps each
        // process's launch-time answer). Before the single-instance guard and any settings or UI work.
        if (args.Contains(MacAccessibility.CheckPermissionsArgument, StringComparer.OrdinalIgnoreCase))
        {
            Environment.Exit(MacAccessibility.PermissionBits());
            return;
        }

        // Build R: renamed app — copy the old OpenTabletArtist settings over once, before anything reads them.
        if (OperatingSystem.IsMacOS() && Environment.GetEnvironmentVariable(AppPaths.OverrideVariable) is null or "")
            SettingsMigration.Migrate(AppPaths.PreviousLocalAppData, AppPaths.LegacyLocalAppData, AppPaths.LocalAppData);

        // Automatic settings backup on the first launch of a new version (keeps the last 5).
        SettingsBundle.AutoBackupIfVersionChanged();

        LaunchInBackground = args.Contains(StartupService.BackgroundArgument, StringComparer.OrdinalIgnoreCase);
        // Build P: a macOS login item (SMAppService.mainApp) can't pass --background, so treat a launch right
        // after login with automatic start chosen as a background launch (menu-bar icon only). UNVERIFIED on a Mac.
        if (!LaunchInBackground && OperatingSystem.IsMacOS()
            && AutoStartCoordinator.Default.IsLikelyLoginLaunch(AutoStartCoordinator.LoginSessionAge))
            LaunchInBackground = true;
        // Version 7 test 5: also hidden when macOS reopens the app at login (window restore), not only via the login item.
        if (OperatingSystem.IsMacOS())
        {
            AutoStartCoordinator.TurnOffWindowRestore();
            MacLoginItemService.MigrateFromAgent();
            MacLoginItemService.EnsureMatchesChoice(AppSettings.Get(AutoStartCoordinator.ChoiceKey));
            if (!LaunchInBackground && AutoStartCoordinator.Default.IsLoginTimeLaunch(AutoStartCoordinator.LoginSessionAge))
                LaunchInBackground = true;
            AppLog.Info($"Login check: start hidden = {LaunchInBackground}.");
        }
        // Version 1: a launch by the login agent passes --background (above). The heuristic stays for the older
        // mainApp login item, which passes no arguments.
        // If another instance is already running, it's been signalled to surface its window — exit
        // now so we don't spawn a duplicate window + tray icon.
        // Item 26 (#28): a settings file given to this copy goes to the running one, not lost when we exit.
        if (!Instance.TryAcquire(Services.SettingsFileArgs.From(args)))
        {
            // TASKS #74: leave a trace, so two copies opened one after the other can be told apart in the log.
            AppLog.Info($"Another copy of Tablet App for Mac is already running; it was asked to come to the front. "
                      + $"This copy (process {Environment.ProcessId}, {AppContext.BaseDirectory}) quits.");
            Instance.Dispose();
            return;
        }

        // TASKS #74: which copy is running, so a driver left behind by another copy can be traced.
        AppLog.Info($"App started: process {Environment.ProcessId}, from {AppContext.BaseDirectory}");
        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            Instance.Dispose();
        }
        AppLog.Info($"App closed normally (process {Environment.ProcessId}).");

        // By here the app has shut down gracefully: the window's Closed handler already ran the full
        // MainViewModel.Dispose() chain (cancelling the connect/poll loops, disposing the daemon RPC +
        // pipe, destroying the hotkey window, stopping the foreground watcher, etc.). Force immediate
        // process termination so the .exe file lock is released at once, instead of lingering for a
        // few seconds while the CLR drains background threads (StreamJsonRpc reader, thread-pool waits)
        // and runs finalizers — which was blocking rebuilds right after Quit (#58). The bundled OTD
        // daemon is a separate process and is unaffected.
        Environment.Exit(0);
    }

    /// <summary>Writes the bundle report next to the argument that follows <see cref="VerifyBundleArgument"/>
    /// (or to <c>bundle-verification.txt</c> beside the app), and returns 0 only when every component is
    /// present and consistent.</summary>
    private static int RunBundleVerification(string[] args)
    {
        var index = Array.FindIndex(args,
            a => string.Equals(a, VerifyBundleArgument, StringComparison.OrdinalIgnoreCase));
        var outputPath = index >= 0 && index + 1 < args.Length && !args[index + 1].StartsWith('-')
            ? args[index + 1]
            : Path.Combine(AppContext.BaseDirectory, "bundle-verification.txt");

        var checks = BundleVerification.Run(AppContext.BaseDirectory);
        var report = BundleVerification.Report(checks);

        try { File.WriteAllText(outputPath, report); }
        catch (Exception ex)
        {
            // Nowhere to report the report. Say so through the exit code at least.
            System.Diagnostics.Debug.WriteLine($"Couldn't write {outputPath}: {ex.Message}");
            return 2;
        }

        return checks.All(c => c.Ok) ? 0 : 1;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
