using System;

namespace OpenTabletArtist.Services;

/// <summary>
/// V33 #285: a way for the app's logic to ask for "quit and open again" without knowing how the window side does it.
/// The app sets <see cref="Hook"/> when it starts (SetupWindow.Restart: a small helper waits for us to quit normally, then
/// reopens the bundle). Tests and the Linux build leave it unset, and the caller then tells the user to quit and reopen.
/// </summary>
public static class AppRelaunch
{
    public static Action? Hook { get; set; }

    /// <summary>Quit and reopen the app. False when this run can't (no hook): the caller says so instead.</summary>
    public static bool Request()
    {
        if (Hook is not { } hook) return false;
        try { hook(); return true; }
        catch (Exception ex) { AppLog.Warn("Couldn't restart the app.", ex); return false; }
    }
}
