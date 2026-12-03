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
    internal const string ModeSearchName = "RingModeSearch", CentreSearchName = "RingCentreSearch";

    public static void FillMode(MenuFlyout menu, RingModeRow row)
    {
        menu.Items.Clear();
        if (row.Actions is not { } list || !row.CanEdit) return;
        var pairs = ActionPairs.AsList(list);
        Task Pick(AppAction entry)
        {
            if (ActionPairs.FromEntry(list, entry) is { } pair) row.ChoosePair(pair);
            return Task.CompletedTask;
        }
        var find = KeyActionSearch.FindItem(pairs, Pick, menu.Target);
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
                    Header = $"{pair.Name}   ({AuxKeyBinding.DescribeCombo(pair.Clockwise.Combo)} / {AuxKeyBinding.DescribeCombo(pair.Anticlockwise.Combo)})",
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
    }

    public static void FillCentre(MenuFlyout menu, RingModesEditor editor)
    {
        menu.Items.Clear();
        if (editor.Actions is not { } list || !editor.CanEdit) return;
        var find = KeyActionSearch.FindItem(list, editor.ChooseCentreActionAsync, menu.Target);
        find.Name = CentreSearchName;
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
                    try { await editor.ChooseCentreActionAsync(a); }
                    catch (Exception ex) { AppLog.Warn($"Couldn't set the centre button to {a.Name}.", ex); }
                };
                g.Items.Add(item);
            }
            menu.Items.Add(g);
        }
    }
}
