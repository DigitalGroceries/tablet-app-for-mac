using System.IO;
using Avalonia.Headless.XUnit;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V35 #346 (Digital Groceries' build 1 test, 16 Dec 2026): "Choose app…" greyed out every app in the macOS picker.</summary>
public class ChooseAppPickerTests
{
    [AvaloniaFact]
    public void The_picker_asks_macOS_for_apps_by_their_own_type_only()
    {
        var t = RadialMenuEditorDialog.AppsFileType;
        Assert.Contains("com.apple.application-bundle", t.AppleUniformTypeIdentifiers!);
        Assert.Contains("com.apple.application", t.AppleUniformTypeIdentifiers!);
        // V35 #346b (build 2): Avalonia's Mac picker takes a filter's extensions first and then skips its type IDs, so any pattern
        // (here "*.app", a plain-file type to macOS) greys out every app again. No patterns, no MIME types.
        Assert.True(t.Patterns is null || t.Patterns.Count == 0);
        Assert.True(t.MimeTypes is null || t.MimeTypes.Count == 0);
    }

    [AvaloniaFact]
    public void Only_a_real_app_is_taken()
    {
        var root = Path.Combine(Path.GetTempPath(), "choose-app-" + Path.GetRandomFileName());
        var real = Path.Combine(root, "Real.app");
        Directory.CreateDirectory(Path.Combine(real, "Contents"));
        File.WriteAllText(Path.Combine(real, "Contents", "Info.plist"), "<plist/>");
        var fake = Path.Combine(root, "Fake.app");
        Directory.CreateDirectory(fake);
        var notApp = Path.Combine(root, "Notes");
        Directory.CreateDirectory(Path.Combine(notApp, "Contents"));
        File.WriteAllText(Path.Combine(notApp, "Contents", "Info.plist"), "<plist/>");
        try
        {
            Assert.True(RadialMenuEditorDialog.IsApp(real));
            Assert.True(RadialMenuEditorDialog.IsApp(real + "/"));
            Assert.False(RadialMenuEditorDialog.IsApp(fake));     // only an .app name
            Assert.False(RadialMenuEditorDialog.IsApp(notApp));   // not .app
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>V35 3a7 test A9 (Digital Groceries, 19 Dec 2026: "When I choose app the tablet app still shows «No app chosen yet»"): Avalonia's
    /// picker dropped the chosen app (a folder), so macOS's own panel answers now, and what it picks is taken.</summary>
    [AvaloniaFact]
    public async System.Threading.Tasks.Task The_app_picked_in_the_macOS_panel_is_taken()
    {
        var root = Path.Combine(Path.GetTempPath(), "choose-app-" + Path.GetRandomFileName());
        var real = Path.Combine(root, "Real.app");
        Directory.CreateDirectory(Path.Combine(real, "Contents"));
        File.WriteAllText(Path.Combine(real, "Contents", "Info.plist"), "<plist/>");
        var owner = new Avalonia.Controls.Window();
        try
        {
            OpenTabletArtist.Services.MacAppPicker.Override = _ => new OpenTabletArtist.Services.MacAppPicker.Result(true, real + "/");
            Assert.Equal(real, await RadialMenuEditorDialog.PickAppAsync(owner));
            OpenTabletArtist.Services.MacAppPicker.Override = _ => new OpenTabletArtist.Services.MacAppPicker.Result(true, null);   // closed
            Assert.Null(await RadialMenuEditorDialog.PickAppAsync(owner));
            OpenTabletArtist.Services.MacAppPicker.Override = _ => new OpenTabletArtist.Services.MacAppPicker.Result(true, root);   // not an app
            Assert.Null(await RadialMenuEditorDialog.PickAppAsync(owner));
        }
        finally
        {
            OpenTabletArtist.Services.MacAppPicker.Override = null;
            Directory.Delete(root, true);
        }
    }

    [AvaloniaFact]
    public void A_test_run_never_opens_the_real_macOS_panel()
    {
        OpenTabletArtist.Services.MacAppPicker.Override = null;
        Assert.Null(OpenTabletArtist.Services.MacAppPicker.Pick("Choose app…"));
    }
}
