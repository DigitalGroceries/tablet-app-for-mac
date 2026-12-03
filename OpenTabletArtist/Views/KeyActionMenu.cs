using System;
using System.Linq;
using Avalonia.Controls;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;

namespace OpenTabletArtist.Views;

/// <summary>
/// V33 #287 (Digital Groceries 2 Dec 2026: "the user can choose a label according to the app he is setting up instead of searching what
/// keyboard combination executes the action in that specific app"): when a key's menu opens, its first item is "{App} actions ▸", one
/// sub-menu per group (Transport, Markers…), each action showing its default shortcut. Picking one sets the key's shortcut and its label.
/// Built when the menu opens, because the list depends on the application chosen in the Application row.
/// </summary>
public static class KeyActionMenu
{
    internal const string Tag = "KeyActions";

    public static void Fill(MenuFlyout menu, ButtonBinding key)
    {
        foreach (var old in menu.Items.OfType<Control>().Where(c => Equals(c.Tag, Tag)).ToList()) menu.Items.Remove(old);
        if (key.Actions is not { } list || !key.CanEdit) return;

        var top = new MenuItem { Header = key.ActionsHeader, Tag = Tag, Name = "KeyActionsMenu" };
        foreach (var (group, actions) in list.Groups)
        {
            var g = new MenuItem { Header = group };
            foreach (var a in actions)
            {
                var item = new MenuItem
                {
                    Header = $"{a.Name}   ({AuxKeyBinding.DescribeCombo(a.Combo)})",
                    Tag = a,
                };
                ToolTip.SetTip(item, a.Official);
                item.Click += async (_, _) =>
                {
                    try { await key.ChooseActionAsync(a); }
                    catch (Exception ex) { AppLog.Warn($"Couldn't set {list.App} action {a.Name}.", ex); }
                };
                g.Items.Add(item);
            }
            top.Items.Add(g);
        }
        menu.Items.Insert(0, top);
        // V33 #293 (Digital Groceries 3 Dec 2026, named by him: "Search tool or action"): the search box, first in the menu.
        menu.Items.Insert(0, KeyActionSearch.FindItem(key, list, menu.Target));
        menu.Items.Insert(2, new Separator { Tag = Tag });
    }
}
