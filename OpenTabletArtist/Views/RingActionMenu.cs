using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;

namespace OpenTabletArtist.Views;

/// <summary>
/// V33 #303 (Digital Groceries 3 Dec 2026: "The Touch Ring Centre Toggle button and the Touch ring should have the same functionality as
/// the ExpressKeys so any app can be easily setup the same way." - agreed): the "{App} actions…" menu of a ring mode and of the centre
/// button, built when it opens. Both start with "Search tool or action", then the application's actions by group. A mode lists pairs
/// (one pick sets clockwise and anticlockwise and names the mode); the centre button lists single actions, as an ExpressKey does.
/// </summary>
public static class RingActionMenu
{
    internal const string ModeSearchName = "RingModeSearch", CentreSearchName = "RingCentreSearch", SinglesSearchName = "RadialSliceSearch",
        ModeClearName = "RingModeClear", CentreEditName = "RingCentreEdit", CentreClearName = "RingCentreClear";

    /// <summary>The menu opened last (tests).</summary>
    internal static MenuFlyout? LastOpened { get; private set; }

    // Build 5 fix (Digital Groceries' test, 3 Dec 2026: "When clicked the button shows a hairline thin something next to it on the left but
    // no menu"): a MenuFlyout that is empty when it first opens keeps a 2-pixel presenter even when its Opening event fills it (the
    // ExpressKey menu never hit this: Edit… and Clear are always in it). So each click builds a new menu, full, and only then shows it.
    public static MenuFlyout OpenMode(Button button, RingModeRow row) => Show(button, m => FillMode(m, row, button));

    public static MenuFlyout OpenCentre(Button button, RingModesEditor editor) => Show(button, m => FillCentre(m, editor, button));

    /// <summary>V33 #305: the same menu of single actions for anything that takes one (a radial menu slice).</summary>
    public static MenuFlyout OpenSingles(Button button, AppActionList list, Func<AppAction, Task> pick) =>
        Show(button, m => FillSingles(m, list, pick, button, SinglesSearchName));

    private static MenuFlyout Show(Button button, Action<MenuFlyout> fill)
    {
        var menu = new MenuFlyout { Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedLeft };
        fill(menu);
        LastOpened = menu;
        if (menu.Items.Count > 0) menu.ShowAt(button);
        return menu;
    }

    public static void FillMode(MenuFlyout menu, RingModeRow row, Control? anchor = null)
    {
        menu.Items.Clear();
        if (row.Actions is not { } list || !row.CanEdit) return;
        var pairs = ActionPairs.AsList(list);
        Task Pick(AppAction entry)
        {
            if (ActionPairs.FromEntry(list, entry) is { } pair) row.ChoosePair(pair);
            return Task.CompletedTask;
        }
        var find = KeyActionSearch.FindItem(pairs, Pick, anchor ?? menu.Target,
            e => ActionPairs.FromEntry(list, e) is { } p ? ActionPairs.Label(p) : e.Name, q => SingleOnly(q, list));
        find.Name = ModeSearchName;
        menu.Items.Add(find);
        menu.Items.Add(new Separator());
        foreach (var (group, entries) in pairs.Groups)
        {
            var g = new MenuItem { Header = group };
            foreach (var e in entries)
            {
                var pair = ActionPairs.FromEntry(list, e)!;
                var item = new MenuItem
                {
                    Header = ActionPairs.Label(pair),
                    Tag = pair,
                };
                ToolTip.SetTip(item, e.Official);
                item.Click += (_, _) => row.ChoosePair(pair);
                g.Items.Add(item);
            }
            menu.Items.Add(g);
        }
        if (pairs.Groups.Count == 0)
            menu.Items.Add(new MenuItem { Header = Localizer.Te("tablet.ring.no_pairs", "This application's list has no pairs for a ring"), IsEnabled = false });
        // V33 #303, rest: Clear, as on an ExpressKey's menu.
        menu.Items.Add(new Separator());
        var clear = new MenuItem { Header = Localizer.Te("tablet.key.clear", "Clear"), Name = ModeClearName };
        clear.Click += (_, _) => row.Clear();
        menu.Items.Add(clear);
    }

    /// <summary>V33 #303 (Digital Groceries 3 Dec 2026, on "Stop" finding nothing in a mode: "if the Stop command exist anywhere in Logic let
    /// the app show text explaining" it): when the words find no pair but do find a single action, the search says why it isn't
    /// there and where it can go. Null when the app has no such action either (the usual "Nothing found").</summary>
    internal static string? SingleOnly(string query, AppActionList list)
    {
        var single = ActionSearch.Find(query, list);
        if (single.Count == 0) return null;
        return Localizer.Te("tablet.ring.single_only",
                "\"{action}\" is a single action, so a ring mode can't use it: a mode needs a pair, one action for each turning direction. The Centre button can: choose it in \"{app} actions…\" beside Centre button.")
            .Replace("{action}", single[0].Name).Replace("{app}", list.App);
    }

    public static void FillCentre(MenuFlyout menu, RingModesEditor editor, Control? anchor = null)
    {
        menu.Items.Clear();
        if (!editor.CanEdit) return;
        if (editor.Actions is { } list)
        {
            FillSingles(menu, list, editor.ChooseCentreActionAsync, anchor, CentreSearchName);
            menu.Items.Add(new Separator());
        }
        // V33 #303, rest: Edit… (the full editor) and Clear, as on an ExpressKey's menu.
        if (editor.CanEditCentre)
        {
            var edit = new MenuItem { Header = Localizer.Te("tablet.key.edit", "Edit…"), Name = CentreEditName };
            edit.Click += async (_, _) =>
            {
                try { await editor.EditCentreAsync(); }
                catch (Exception ex) { AppLog.Warn("Couldn't edit the Touch Ring centre button.", ex); }
            };
            menu.Items.Add(edit);
        }
        var clear = new MenuItem { Header = Localizer.Te("tablet.key.clear", "Clear"), Name = CentreClearName };
        clear.Click += async (_, _) =>
        {
            try { await editor.ClearCentreAsync(); }
            catch (Exception ex) { AppLog.Warn("Couldn't clear the Touch Ring centre button.", ex); }
        };
        menu.Items.Add(clear);
    }

    /// <summary>Search, then the application's single actions by group; a pick calls <paramref name="pick"/>.</summary>
    public static void FillSingles(MenuFlyout menu, AppActionList list, Func<AppAction, Task> pick, Control? anchor, string searchName)
    {
        menu.Items.Clear();
        var find = KeyActionSearch.FindItem(list, pick, anchor ?? menu.Target);
        find.Name = searchName;
        menu.Items.Add(find);
        menu.Items.Add(new Separator());
        foreach (var (group, actions) in list.Groups)
        {
            var g = new MenuItem { Header = group };
            foreach (var a in actions)
            {
                var item = new MenuItem { Header = $"{a.Name}   ({AuxKeyBinding.DescribeCombo(a.Combo)})", Tag = a };
                ToolTip.SetTip(item, a.Official);
                item.Click += async (_, _) =>
                {
                    try { await pick(a); }
                    catch (Exception ex) { AppLog.Warn($"Couldn't set {list.App} action {a.Name}.", ex); }
                };
                g.Items.Add(item);
            }
            menu.Items.Add(g);
        }
    }
}
