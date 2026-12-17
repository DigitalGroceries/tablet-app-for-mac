using System.IO;
using Avalonia.Headless.XUnit;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V35 #346 (Digital Groceries' build 1 test, 16 Dec 2026): "Choose app…" greyed out every app in the macOS picker.</summary>
public class ChooseAppPickerTests
{
    [AvaloniaFact]
    public void The_picker_asks_macOS_for_apps_by_their_own_type_and_keeps_the_pattern()
    {
        var t = RadialMenuEditorDialog.AppsFileType;
        Assert.Contains("com.apple.application-bundle", t.AppleUniformTypeIdentifiers!);
        Assert.Contains("com.apple.application", t.AppleUniformTypeIdentifiers!);
        Assert.Contains("*.app", t.Patterns!);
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
}
