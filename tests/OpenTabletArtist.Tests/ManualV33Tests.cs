using System.IO;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Release step 9a (Digital Groceries, 2 Dec 2026: "the manual built into the app must be up to date before the app is
/// packed"): the in-app manual describes each Version 33 change. Every V33 change that users can see adds its line here when it is
/// built, so the pack (which runs every test) refuses an app whose manual doesn't describe it.</summary>
public class ManualV33Tests
{
    static string Manual()
    {
        var d = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "OpenTabletArtist", "AppTray.cs"))) d = d.Parent;
        Assert.NotNull(d);
        return File.ReadAllText(Path.Combine(d!.FullName, "OpenTabletArtist", "Assets", "manual", "manual.md"));
    }

    [Theory]
    [InlineData("#269 green shortcut boxes", "Every shortcut box is a small dark screen with the keys in green")]
    [InlineData("#271/#272 number circles", "Its number circle on the left is as tall as that screen and level with it")]
    [InlineData("#273 tab name", "**Dial** on the 2025 Intuos Pro")]
    [InlineData("#268 pen button 3", "A pen with three buttons (the Pro Pen 3 on the 2025 Intuos Pro, Cintiq Pro 22 and 27, Movink 13) shows a **3** on the pen picture")]   // V35 #342b: one card, chosen on the pen picture
    [InlineData("#267 (a) 3D Touch Ring", "the ring, drawn with a raised rim and a sunken groove round a flat middle")]
    [InlineData("#267 / #273 dial and strip pictures", "a **dial** with ridges round its rim")]
    [InlineData("#267 step 5 dial toggle", "the ExpressKey in the middle of the keys next to it switches its modes, as Wacom's **Dial toggle** does")]
    [InlineData("#282 a folder stands for its app", "you can also choose the folder an app sits in")]
    [InlineData("#279 Add a new tablet", "so you can set up another model, for example one you are going to buy, without unplugging or forgetting the one you have")]
    [InlineData("#278 application icons", "each tile with the app's own icon, as the Finder shows it")]
    [InlineData("#259 ExpressKey Remote", "Wacom's ExpressKey Remote (EKR-100) works through its USB receiver")]
    [InlineData("#273 strip modes", "**Switch modes with** (where a ring has **Centre button**) chooses the ExpressKey that switches its modes")]
    [InlineData("#273 sunken strip and About box", "a slim slot sunk into the tablet")]
    [InlineData("#288 the key's menu from its number or name", "click a key's number, its icon or its name (**Button 1**) to open its menu")]
    [InlineData("#286 custom labels", "the small green screen beside each key's name holds a name of your own")]
    [InlineData("#287 ready-made actions", "Picking one gives the key that action's shortcut and puts its name in the key's label")]
    [InlineData("#315 drawing and 3D apps", "and for drawing and 3D artists Krita, Clip Studio Paint, Corel Painter")]
    [InlineData("#285 import applies at once", "applies the file at once (Version 33)")]
    [InlineData("#289 Home order", "then **Check for updates now**, then **Update automatically**")]
    [InlineData("#288 About beside the keys", "**About ExpressKeys** sits beside the keys")]
    [InlineData("#293 search tool or action", "type what the key should do in your own words, such as **colour picker**")]
    [InlineData("#290 a modifier on its own", "a modifier on its own, such as just **Shift**, can be saved too")]
    [InlineData("first line names the version (Digital Groceries 3 Dec; Version 35 since 16 Dec, 36 since 23 Dec)", "App version 36. British English.")]
    [InlineData("#296-#298 Application row", "**drag** an application's tile along the row to put it where you want it")]
    [InlineData("#303 ring actions", "one pick sets both directions and names the mode")]
    [InlineData("#304 mode circles open the menu", "A mode's number circle opens the same menu")]
    [InlineData("#303 a mode only takes pairs", "the search says so and points you to the centre button")]
    [InlineData("#306 click a tablet", "Click a card to choose that tablet: Home stays, and the chosen tablet's name is in yellow; **double-click** a card to open its settings")]
    [InlineData("#303 centre Edit and Clear", "its menu ends with **Edit…** (the full editor, every tab, as on an ExpressKey) and **Clear**")]
    [InlineData("#303 mode Clear", "A mode's menu ends with **Clear** too")]
    [InlineData("#305 radial actions per application", "a button such as **Logic Pro actions…** gives that slice one of the application's actions")]
    [InlineData("#312/#313 the pop-up follows the window under the pen", "The pop-up shows the slices of the application whose window is under the pen")]
    [InlineData("#308 import onto a similar tablet", "the app asks **Use these settings for your tablet?**")]
    [InlineData("#309 selected tablet in yellow", "the chosen tablet's name is in yellow")]
    [InlineData("#307 drop a settings file", "drop it anywhere on the app's window (Version 33), and it is imported just as with")]
    [InlineData("#267 switch between two wheels", "a switch above the box has one button for each, for example **Dial 1** and **Dial 2**")]
    public void The_manual_describes_the_change(string task, string words) =>
        Assert.True(Manual().Contains(words), $"{task}: the in-app manual does not describe it yet (release step 9a)");
}
