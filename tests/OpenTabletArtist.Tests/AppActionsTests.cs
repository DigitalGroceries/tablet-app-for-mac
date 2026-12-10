using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 #287: the built-in action lists ("Play / Stop" = Space in Logic Pro).</summary>
public class AppActionsTests
{
    /// <summary>The key names macOS can press: the Mac keyboard's own table in the driver (read here because the tests run on Linux).</summary>
    static HashSet<string> MacKeys()
    {
        var t = typeof(OpenTabletDriver.Desktop.Binding.KeyBinding).Assembly
            .GetType("OpenTabletDriver.Desktop.Interop.Input.Keyboard.MacOSVirtualKeyboard")!;
        var map = (System.Collections.IDictionary)t.GetField("EtoKeysymToVK", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        return map.Keys.Cast<string>().ToHashSet();
    }

    [Fact]
    public void EveryListLoads_WithSources_AndEveryKeyExistsOnAMac()
    {
        Assert.NotEmpty(AppActions.All);
        var mac = MacKeys();
        foreach (var list in AppActions.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(list.App));
            Assert.NotEmpty(list.BundleIds);
            Assert.NotEmpty(list.Sources);
            // a web page, or an application's own exported list kept in the team's Tablet folder (Digital Groceries, 3 Dec 2026)
            Assert.All(list.Sources, s => Assert.True(s.Contains("http") || s.StartsWith("Team/Tablet App for Mac/"), s));
            Assert.All(list.All, a => Assert.Contains(a.Combo.Key, mac));
            Assert.All(list.All, a => Assert.False(string.IsNullOrWhiteSpace(a.Official)));
            // one shortcut per action in a list; and names are unique, so a key name says one thing
            Assert.Equal(list.All.Count(), list.All.Select(a => a.Name).Distinct().Count());
            Assert.Equal(list.All.Count(), list.All.Select(a => a.Combo).Distinct().Count());
            Assert.All(list.All, a => Assert.True(a.Name.Length <= OpenTabletArtist.Services.KeyNameStore.MaxLength));
        }
        // no bundle id in two lists
        var ids = AppActions.All.SelectMany(l => l.BundleIds).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [InlineData("Play / Stop", "Space", false, false, false, false)]
    [InlineData("Go to Beginning", "Enter", false, false, false, false)]
    [InlineData("Redo", "Z", false, true, false, true)]
    [InlineData("Go to Left Locator", "Comma", true, true, false, false)]
    [InlineData("Create Marker", "Quote", false, false, true, false)]
    [InlineData("Metronome on/off", "K", false, false, false, false)]
    public void LogicPro_UsesApplesDefaultKeys(string name, string key, bool ctrl, bool shift, bool alt, bool cmd)
    {
        var a = AppActions.For("com.apple.logic10")!.All.Single(x => x.Name == name);
        Assert.Equal(new AuxCombo(ctrl, shift, alt, key, cmd), a.Combo);
    }

    [Theory]
    [InlineData("com.cockos.reaper", "Record", "R", false, false, false, true)]
    [InlineData("com.cockos.reaper", "Next Track", "Down", false, false, true, true)]
    [InlineData("com.steinberg.cubase15", "Record", "Multiply", false, false, false, false)]
    [InlineData("com.steinberg.cubase15", "Rewind", "Subtract", false, false, false, false)]
    [InlineData("com.steinberg.cubase15", "Fast Forward", "Add", false, true, false, false)]
    [InlineData("com.adobe.Photoshop", "Increase Brush Hardness", "RightBracket", false, true, false, false)]
    [InlineData("com.adobe.Photoshop", "Toggle Last State", "Z", false, false, true, true)]
    [InlineData("com.adobe.illustrator", "Unlock All", "D2", false, false, true, true)]
    [InlineData("com.adobe.illustrator", "Line Segment Tool", "Backslash", false, false, false, false)]
    public void DawLists_UseTheirManualsDefaultKeys_WithCmdForCtrlOnAMac(string app, string name, string key, bool ctrl, bool shift, bool alt, bool cmd)
    {
        var a = AppActions.For(app)!.All.Single(x => x.Name == name);
        Assert.Equal(new AuxCombo(ctrl, shift, alt, key, cmd), a.Combo);
    }

    [Theory]
    [InlineData("Multiply", "Num *")]
    [InlineData("Subtract", "Num -")]
    [InlineData("Keypad0", "Num 0")]
    [InlineData("Decimal", "Num .")]
    [InlineData("Comma", ",")]
    public void NumberPadKeys_ShowAsNum(string key, string shown) => Assert.Equal(shown, AuxKeyBinding.KeyDisplayName(key));

    [Fact]
    public void ListsAreFoundByBundleId_IgnoringCase()
    {
        Assert.Equal("Logic Pro", AppActions.For("COM.APPLE.LOGIC10")!.App);
        Assert.Null(AppActions.For("com.example.none"));
        Assert.Null(AppActions.For(null));
    }

    // V33 #315: an id ending in "*" covers the maker's yearly ids; a plain id still has to match whole.
    [Theory]
    [InlineData("com.corel.Painter*", "com.corel.Painter2023", true)]
    [InlineData("com.corel.Painter*", "COM.COREL.PAINTER2026", true)]
    [InlineData("com.corel.Painter*", "com.corel.CorelDRAW", false)]
    [InlineData("com.corel.Painter", "com.corel.Painter2023", false)]
    [InlineData("*", "com.anything", false)]
    [InlineData("*artrage*", "com.ambientdesign.ArtRage6", true)]
    [InlineData("*artrage*", "com.example.paint", false)]
    [InlineData("**", "com.anything", false)]
    [InlineData("*artrage*", "com.AmbientDesign.ArtRage", true)]        // V34: ArtRage 4's real Mac id
    [InlineData("*autodesk.maya*", "com.autodesk.Maya.2024", true)]    // V34: Maya's real Mac id
    [InlineData("*autodesk.maya*", "com.manomaya.fingerworks", false)] // V34: "*maya*" took this app for Maya
    public void StarIdsCoverYearlyIds(string listId, string bundleId, bool covered) =>
        Assert.Equal(covered, AppActions.Matches(listId, bundleId));

    [Theory]
    [InlineData("org.krita", "Krita")]
    [InlineData("org.blenderfoundation.blender", "Blender")]
    [InlineData("jp.co.celsys.CLIPSTUDIOPAINT", "Clip Studio Paint")]
    [InlineData("com.corel.Painter2023", "Corel Painter")]
    [InlineData("com.escapemotions.rebelle", "Rebelle")]
    [InlineData("com.ambientdesign.ArtRage6", "ArtRage")]
    [InlineData("com.maxon.zbrush", "ZBrush")]
    [InlineData("net.maxon.cinema4d", "Cinema 4D")]
    [InlineData("com.autodesk.Maya.2026", "Maya")]
    [InlineData("com.sidefx.houdini", "Houdini")]
    [InlineData("com.adobe.Substance3DPainter", "Substance 3D Painter")]
    [InlineData("com.clo3d.MarvelousDesigner", "Marvelous Designer")]
    public void NewArtAppsAreFound(string bundleId, string app) => Assert.Equal(app, AppActions.For(bundleId)!.App);

    // V33 #315: a "*word*" id must never take an application that has its own exact list.
    [Fact]
    public void ExactIdsAreNeverTakenByAStarId()
    {
        foreach (var list in AppActions.All)
            foreach (var id in list.BundleIds.Where(b => !b.Contains('*')))
                Assert.Same(list, AppActions.For(id));
    }

    [Theory]
    [InlineData("Shift+Cmd+Z", true)]
    [InlineData("Ctrl+Alt+Cmd+P", true)]
    [InlineData("Hyper+Z", false)]
    [InlineData("Cmd+NoSuchKey", false)]
    [InlineData("", false)]
    public void Keys_Parse(string keys, bool ok) => Assert.Equal(ok, AppActions.ParseKeys(keys) != null);

    // V33 #317 (Digital Groceries, 4 Dec 2026: "How can I ask you to list all commands and you decide to cherry pick whatever you
    // like?"): every list holds the maker's everyday commands. An application is let off one only where its maker gives that
    // command no Mac key (the reason is in the list's LEFT-OUT note in the team's Tablet folder).
    static readonly Dictionary<string, string[]> NoMakerKey = new()
    {
        ["Cinema 4D"] = new[] { "cut", "copy", "paste" },            // not in Maxon's Cinema 4D 2026 shortcut list
        ["Houdini"] = new[] { "undo", "redo", "cut", "copy", "paste", "save" },   // Ctrl keys: SideFX shows no Mac key
        ["Marvelous Designer"] = new[] { "cut", "copy", "paste", "save" },          // not on its Mac shortcut guide
        ["RawTherapee"] = new[] { "undo", "redo", "cut", "copy", "paste" },        // RawPedia gives no Mac key for its Ctrl keys
        ["ZBrush"] = new[] { "cut", "copy", "paste" },                // ZBrush has no such commands
    };

    [Fact]
    public void Every_list_has_the_everyday_commands()
    {
        foreach (var list in AppActions.All)
        {
            var names = string.Join(" | ", list.All.Select(a => a.Name.ToLowerInvariant()));
            var excused = NoMakerKey.TryGetValue(list.App, out var e) ? e : Array.Empty<string>();
            foreach (var word in new[] { "undo", "redo", "cut", "copy", "paste", "save" }.Except(excused))
                Assert.True(names.Contains(word), $"{list.App} has no '{word}' command");
        }
    }
}
