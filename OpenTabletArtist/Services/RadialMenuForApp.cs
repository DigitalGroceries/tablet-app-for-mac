using System;
using System.Linq;
using Avalonia;
using OpenTabletArtist.Domain;
using OpenTabletDriver.Desktop.Profiles;

namespace OpenTabletArtist.Services;

/// <summary>
/// V33 #312 and #313 (Digital Groceries 4 Dec 2026, testing build 11). #312: "As long as app is selected in the Applocations row, the radial
/// menu popup should mirror its settings window"; agreed ("ok") as: over the Tablet app itself the pop-up shows the slices of the
/// application chosen in its Application row, the same as the Pen page's picture. #313: "It changes ONLY if the Logic window is already
/// selected in focus before the radial menu is open with the pen button": the pop-up takes the application from the window under the pen,
/// and brings that application to the front, so a slice's shortcut reaches it without a click into it first.
/// When the menu opens, the app works out which application's slices belong there and, when the driver opened other ones, sends it
/// those (the driver's "menu changed" command, which it already takes while the menu is open).
/// </summary>
public static class RadialMenuForApp
{
    /// <summary>The tablet whose menu this is (the shell sets it).</summary>
    public static Func<string?>? Tablet { get; set; }

    /// <summary>The All table's bindings, where the one shared menu lives (the shell sets it).</summary>
    public static Func<BindingSettings?>? AllBindings { get; set; }

    /// <summary>The application chosen in the Application row (bundle id; null = All), when the Tablet page is shown (the shell sets it).</summary>
    public static Func<string?>? ChosenApp { get; set; }

    /// <summary>Tests: stand-ins for the Mac (window under a point, its bundle id, bringing it to the front, this app's process).</summary>
    internal static Func<Point, int?> OwnerAt { get; set; } = MacDesktop.WindowOwnerAt;
    internal static Func<int, string?> BundleOf { get; set; } = MacFrontmostApp.BundleIdOf;
    internal static Func<int, bool> BringToFront { get; set; } = MacDesktop.Activate;
    internal static Func<int> FrontPid { get; set; } = () => MacDesktop.RememberedFrontPid;
    internal static int OwnPid { get; set; } = Environment.ProcessId;

    /// <summary>The menu the pop-up should show for the window under <paramref name="at"/>, or null to leave the driver's as it is.
    /// May bring the application under the pen to the front.</summary>
    public static string? MenuFor(Point at, string? shownMenu)
    {
        if (Tablet?.Invoke() is not { Length: > 0 } tablet) return null;
        if (RadialMenuShare.Current(tablet, AllBindings?.Invoke()) is not { } full) return null;
        if (!RadialMenuJson.Parse(full).Slices.Any(s => s.PerApp is { Count: > 0 })) return null;   // no application has its own slices
        string? app;
        var owner = OwnerAt(at);
        if (owner == null) return null;
        if (owner == OwnPid) app = ChosenApp?.Invoke();                         // #312: over this app, the Application row's choice
        else
        {
            app = BundleOf(owner.Value);                                        // #313: the application under the pen
            if (app == null) return null;
            if (owner.Value != FrontPid() && BringToFront(owner.Value))
                AppLog.Info($"Radial menu: {app} is under the pen, brought it to the front (#313).");
        }
        var want = RadialMenuJson.Serialize(RadialMenuJson.ForApp(RadialMenuJson.Parse(full), RadialMenuShare.AppKey(app)));
        var now = string.IsNullOrWhiteSpace(shownMenu) ? null : RadialMenuJson.Serialize(RadialMenuJson.Parse(shownMenu));
        if (now == want) return null;
        AppLog.Info($"Radial menu: showing the slices of {app ?? "All"} (#312/#313).");
        return want;
    }
}
