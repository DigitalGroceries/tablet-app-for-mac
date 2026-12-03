using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 (Digital Groceries 3 Dec 2026, testing an import: "After the 'Settings imported' message it gives the card 'Quit Tablet App
/// for Mac?'"): the app's own restart (after an import, from setup) quits without asking; the menu-bar Quit items still ask.</summary>
public class RestartWithoutAskingTests
{
    private static string Tray()
    {
        var dir = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenTabletArtist", "AppTray.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "OpenTabletArtist", "AppTray.cs"));
    }

    [Fact]
    public void TheAppsOwnRestart_DoesNotAsk_ButTheMenuQuitsDo()
    {
        var s = Tray();
        Assert.Matches(new Regex(@"public void QuitAndStopDaemon\(\) => Quit\(stopDaemon: true, ask: false\);"), s);
        Assert.Matches(new Regex(@"_quitStopItem\.Click \+= \(_, _\) => Quit\(stopDaemon: true\);"), s);   // the menu item asks
        Assert.Matches(new Regex(@"if \(ask\)\s*\{\s*_window\.BringToFront\(""quit""\);\s*if \(!await Helpers\.Dialogs\.ShowConfirmAsync"), s);
    }
}
