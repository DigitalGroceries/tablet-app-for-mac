using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;

namespace OpenTabletArtist.Views;

/// <summary>
/// V35 #358 (the owner, 17 Dec 2026: "Can you add the same «Peer app» actions to choose from for the pen buttons the way it is for the
/// tablet ExpressKeys?" / "They should work just like they do in the ExperessKeys"): a pen button's Change…, Long press… and Double press…
/// open the ExpressKey menu, the same items in the same order: "Search tool or action" and "{App} actions ▸ group ▸ action (shortcut)"
/// when the Application row has an application with an action list (KeyActionMenu), a separator, then Edit… (the chooser), Clear and
/// Turn off / Turn on. The button's own press has no Off switch, so its Turn off is shown greyed.
/// </summary>
public static class PenActionMenu
{
    internal const string EditName = "PenMenuEdit", ClearName = "PenMenuClear", ToggleName = "PenMenuToggle";

    /// <summary>The last menu opened (tests).</summary>
    public static MenuFlyout? LastOpened { get; private set; }

    public static MenuFlyout Open(Button button, PenSwitchRowViewModel row, PenPress press)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        Fill(menu, row, press, button);
        LastOpened = menu;
        if (menu.Items.Count > 0) menu.ShowAt(button);
        return menu;
    }

    /// <summary>The same menu opened under any control (the new Pen page's Eraser circle and press boxes, V36 item 57).</summary>
    public static MenuFlyout OpenAt(Control anchor, PenSwitchRowViewModel row, PenPress press)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        Fill(menu, row, press, anchor);
        LastOpened = menu;
        if (menu.Items.Count > 0) menu.ShowAt(anchor);
        return menu;
    }

    public static void Fill(MenuFlyout menu, PenSwitchRowViewModel row, PenPress press, Control? anchor)
    {
        menu.Items.Clear();
        var edit = new MenuItem
        {
            Header = Localizer.Te("tablet.key.edit", "Edit…"), Name = EditName, IsEnabled = row.CanEdit,
            Command = press switch
            {
                PenPress.Long => row.ChooseLongPressCommand,
                PenPress.Double => row.ChooseDoublePressCommand,
                _ => row.ChooseActionCommand,
            },
        };
        var clear = new MenuItem { Header = Localizer.Te("tablet.key.clear", "Clear"), Name = ClearName, IsEnabled = row.CanClearPress(press) };
        clear.Click += (_, _) => Run(() => row.ClearPress(press), $"Pen button {row.PenButtonIndex}: Clear");
        var toggle = new MenuItem { Header = row.ToggleHeader(press), Name = ToggleName, IsEnabled = row.CanTogglePress(press) };
        toggle.Click += (_, _) => Run(() => row.TogglePress(press), $"Pen button {row.PenButtonIndex}: {row.ToggleHeader(press)}");
        menu.Items.Add(edit);
        menu.Items.Add(clear);
        if (row.Kind != OpenTabletArtist.Domain.PenSwitchKind.Tip) menu.Items.Add(toggle);   // V36 item 67a: the tip has no Off
        if (row.Actions is { } list && row.CanEdit)
            KeyActionMenu.InsertActions(menu, list, row.ActionsHeader, a => row.ChooseAppAction(press, a), anchor);
    }

    static async void Run(Func<Task> action, string what)
    {
        try { await action(); }
        catch (Exception ex) { AppLog.Warn($"{what} failed.", ex); }
    }
}
