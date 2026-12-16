using System;
using System.Diagnostics;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Attributes;
using OpenTabletDriver.Plugin.Tablet;

namespace OpenTabletArtist.Dynamics;

/// <summary>
/// Version 35 (TASKS #343; jhalmos on Reddit, ~13 Dec 2026: "are not able to assign apps to the function keys?"): an
/// ExpressKey, Touch Ring centre button or pen button that opens an app, or brings it to the front when it is already
/// open, like the radial menu's "Open an app". Acts once per press (holding it does not repeat).
/// </summary>
[PluginName("Tablet App for Mac - Open app")]
public class OpenAppBinding : IStateBinding
{
    [Property("App"), ToolTip("The app to open: its path, such as /Applications/Safari.app, or its bundle id.")]
    public string? App { set; get; }

    public void Press(TabletReference tablet, IDeviceReport report)
    {
        if (!Open(App, out var why))
            Log.Write("Open app", "Open app not done: " + why, LogLevel.Warning);
    }

    public void Release(TabletReference tablet, IDeviceReport report) { }

    /// <summary>The arguments for /usr/bin/open: "-a path" for an app path, "-b id" for a bundle id; null when there is no app.</summary>
    public static string[]? OpenArguments(string? app)
    {
        if (string.IsNullOrWhiteSpace(app)) return null;
        app = app.Trim();
        return app.EndsWith(".app", StringComparison.OrdinalIgnoreCase) || app.EndsWith(".app/", StringComparison.OrdinalIgnoreCase)
            || app.Contains('/')
            ? new[] { "-a", app }
            : new[] { "-b", app };
    }

    internal static bool Open(string? app, out string why)
    {
        var args = OpenArguments(app);
        if (args == null) { why = "no app chosen."; return false; }
        if (!OperatingSystem.IsMacOS()) { why = "only on macOS."; return false; }
        try
        {
            var psi = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            Process.Start(psi)?.Dispose();
            why = "";
            return true;
        }
        catch (Exception ex)
        {
            why = $"{app}: {ex.GetType().Name}: {ex.Message}";
            return false;
        }
    }

    public override string ToString() => $"Open app: {App}";
}
