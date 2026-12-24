using System;
using System.CommandLine;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.RPC;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Components;

namespace OpenTabletDriver.Daemon
{
    class CommandLineOptions
    {
        public DirectoryInfo? AppDataDirectory { get; set; }
        public DirectoryInfo? ConfigurationDirectory { get; set; }
    }

    partial class Program
    {
        private static bool s_writeLineFailed;

        static async Task Main(string[] args)
        {
            Log.Output += (sender, message) =>
            {
                var formattedMessage = Log.GetStringFormat(message);

                if (s_writeLineFailed)
                    return;

                try { Console.WriteLine(formattedMessage); }
                catch { s_writeLineFailed = true; }
            };

            var cmdLineOptions = ParseCmdLineOptions(args);

            if (!string.IsNullOrWhiteSpace(cmdLineOptions.AppDataDirectory?.FullName))
                AppInfo.Current.CommandLineAppDataDirectory = cmdLineOptions.AppDataDirectory.FullName;
            if (!string.IsNullOrWhiteSpace(cmdLineOptions.ConfigurationDirectory?.FullName))
                AppInfo.Current.CommandLineConfigurationDirectory = cmdLineOptions.ConfigurationDirectory.FullName;

            await StartDaemon();
        }

        /// <summary>Tablet App for Mac (TASKS #74): exit code when another driver already holds the lock. The app
        /// reads it (DriverProcessFinder.AlreadyRunningExitCode).</summary>
        internal const int AlreadyRunningExitCode = 3;

        [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "getppid")]
        private static extern int GetParentPid();

        private static string ParentProcessId()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return "unknown";
            try { return GetParentPid().ToString(); }
            catch { return "unknown"; }
        }

        // A client (the app) closing its connection leaves StreamJsonRpc tasks that fail with
        // "Cannot access a disposed object" or ConnectionLostException; that is normal, not an error.
        internal static bool IsClosedRpcConnection(AggregateException ex)
        {
            var inner = ex.Flatten().InnerExceptions;
            return inner.Count > 0 && inner.All(i =>
                i is ObjectDisposedException { ObjectName: "StreamJsonRpc.JsonRpc" }
                || i.GetType().FullName == "StreamJsonRpc.ConnectionLostException");
        }

        static async Task StartDaemon()
        {
            using var instance = new Instance("OpenTabletDriver.Daemon");
            if (instance.AlreadyExists)
            {
                Console.WriteLine("OpenTabletDriver Daemon is already running.");
                Thread.Sleep(1000);
                // Tablet App for Mac (TASKS #74): say so with our own exit code. Exit 0 here looked like a driver
                // that started and stopped by itself, and the app reported "an incomplete install" while the real
                // cause was another driver still holding this lock.
                Environment.ExitCode = AlreadyRunningExitCode;
                return;
            }

            // Tablet App for Mac (TASKS #74): who started this driver and from where, so a driver left behind by
            // another copy of the app can be traced in the log.
            Log.Write("Daemon", $"Driver started: process {Environment.ProcessId}, parent process {ParentProcessId()}, {Environment.ProcessPath}");

            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                if (IsClosedRpcConnection(e.Exception))
                    Log.Debug("JsonRpc", "A client connection closed: " + e.Exception.InnerException?.Message);
                else
                    Log.Exception(e.Exception);
                e.SetObserved();
            };

            var host = GetRpcHost();

            var cts = new CancellationTokenSource();
            bool tokenCancelled = false;
            bool daemonRunning = false;

            // Handle SIGINT
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true; // must set to true otherwise we can't wait gracefully
                Log.Debug("CancelKeyPressHandler", "Handling Ctrl+C/SIGINT");
                CloseDaemon();
            };

            // Handle SIGHUP
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                PosixSignal[] trappedSignals = [PosixSignal.SIGHUP];

                foreach (var signal in trappedSignals)
                    PosixSignalRegistration.Create(signal,
                        [SuppressMessage("ReSharper", "AccessToModifiedClosure")] (_) =>
                        {
                            // Tablet App for Mac (TASKS #74): at Write level, so a stop by SIGHUP shows in the log file.
                            Log.Write("signal", (Enum.GetName(signal) ?? "<unknown signal>") + ": stopping the driver");
                            CloseDaemon();
                        });
            }

            // Tablet App for Mac (#73, v27): handle SIGTERM ourselves. The app stops the driver politely with SIGTERM so the
            // driver can let go of a held mouse button, but .NET does NOT run the Unloading handler below on SIGTERM:
            // a test process with exactly this shape was simply terminated (exit 143) and its clean-up never ran. With
            // this registration the clean-up runs (exit 0). Cancel = true: the main thread finishes on its own, after
            // ReleaseAllHeldButtons, instead of the process dying the moment this handler returns.
            PosixSignalRegistration? sigTerm = null;
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                sigTerm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx =>
                {
                    ctx.Cancel = true;
                    Log.Write("signal", "SIGTERM: stopping the driver and letting go of held mouse buttons");
                    CloseDaemon();
                });
            }

            // Handle other termination operations (SIGTERM, etc.)
            AssemblyLoadContext.Default.Unloading += _ =>
            {
                Log.Write("AssemblyLoadContext.Unloading", "Terminating daemon..");
                CloseDaemon();
            };

            try
            {
                daemonRunning = true;
                var daemon = BuildDaemon();
                await host.Run(daemon, cts.Token);
                // Tablet App for Mac (#73): let go of any mouse button the pen still holds before this process
                // exits; macOS would otherwise keep that button pressed with nobody left to release it.
                try { daemon.ReleaseAllHeldButtons(); }
                catch (Exception e) { Log.Write("ProgramMain", $"Couldn't release the held mouse buttons on exit: {e.Message}", LogLevel.Warning); }
                daemonRunning = false;
                Log.Write("ProgramMain", "Daemon gracefully stopped");
                GC.KeepAlive(sigTerm); // a collected registration would stop handling SIGTERM
            }
            catch (Exception e)
            {
                daemonRunning = false;
                Log.Exception(e, LogLevel.Fatal);
                Environment.Exit(1);
            }

            return;

            void CloseDaemon()
            {
                if (tokenCancelled) // don't cancel twice
                    return;

                tokenCancelled = true;
                cts.CancelAsync();

                Log.Write("closeDaemon", "Waiting for daemon to terminate");

                // ReSharper disable once LoopVariableIsNeverChangedInsideLoop
                // ReSharper disable once AccessToModifiedClosure
                while (daemonRunning)
                    Thread.Sleep(100);

                Log.Write("closeDaemon", "Waiting for daemon finished");
            }
        }

        private static RpcHost<DriverDaemon> GetRpcHost()
        {
            // Pen reports (tablet debugging) are skipped for a client that is behind (user report 24 Dec 2026).
            var host = new RpcHost<DriverDaemon>("OpenTabletDriver.Daemon", [nameof(DriverDaemon.DeviceReport)]);
            host.ConnectionStateChanged += (sender, state) =>
                Log.Write("IPC", $"{(state ? "Connected to" : "Disconnected from")} a client.", LogLevel.Debug);
            return host;
        }

        static CommandLineOptions ParseCmdLineOptions(string[] args)
        {
            var cmdLineOptions = new CommandLineOptions();

            var rootCommand = new RootCommand("OpenTabletDriver")
            {
                TreatUnmatchedTokensAsErrors = true
            };

            var appDataOption = new Option<DirectoryInfo>("--appdata", "-a")
            {
                Description = "Application data directory",
            }.AcceptLegalFilePathsOnly();

            var configOption = new Option<DirectoryInfo>("--config", "-c")
            {
                Description = "Configuration directory",
            }.AcceptExistingOnly();

            rootCommand.Options.Add(appDataOption);
            rootCommand.Options.Add(configOption);

            var parseResult = rootCommand.Parse(args);
            if (parseResult.Errors.Any())
            {
                Log.Write(nameof(ParseCmdLineOptions), $"Command line parsing errors encountered: {string.Join(",", parseResult.Errors.Select(x => x.Message))}", LogLevel.Error);
                Environment.Exit(1);
            }

            cmdLineOptions.AppDataDirectory = parseResult.RootCommandResult.GetValue(appDataOption);
            cmdLineOptions.ConfigurationDirectory = parseResult.RootCommandResult.GetValue(configOption);

            if (parseResult.Action is not null)
            {
                parseResult.Invoke();
                Environment.Exit(0);
            }

            return cmdLineOptions;
        }

        static DriverDaemon BuildDaemon()
        {
            return new DriverDaemon(new DriverBuilder()
                .ConfigureServices(serviceCollection =>
                {
                    serviceCollection.AddSingleton<IDeviceConfigurationProvider, DesktopDeviceConfigurationProvider>();
                    serviceCollection.AddSingleton<IReportParserProvider, DesktopReportParserProvider>();
                })
                .Build<Driver>(out _)
            );
        }
    }
}
