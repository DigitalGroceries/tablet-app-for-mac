using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 #303, the rest (Digital Groceries 3 Dec 2026: the Touch Ring "should have the same functionality as the ExpressKeys";
/// "You decide"): the centre button's menu has Edit… (the full editor) and Clear and it has its own typed name; a mode's menu has Clear.</summary>
public class RingCentreEditClearTests
{
    private static (RingModesEditor Editor, List<IReadOnlyList<RingMode>> Saved, List<RingCentre> Centres, List<string?> Names)
        Editor(string? app = "com.adobe.Photoshop", AuxBinding? edited = null, string? name = null)
    {
        var saved = new List<IReadOnlyList<RingMode>>();
        var centres = new List<RingCentre>();
        var names = new List<string?>();
        var e = new RingModesEditor(0, RingModeBinding.Defaults, true, true, true,
            (_, _) => Task.FromResult<AuxBinding?>(edited), null, m => { saved.Add(m); return Task.CompletedTask; },
            setCentre: (c, m) => { centres.Add(c); return Task.FromResult(true); })
        {
            Actions = app == null ? null : AppActions.For(app),
            CentreCustomName = name,
            ApplyCentreName = n => { names.Add(n); return Task.FromResult(n); },
        };
        return (e, saved, centres, names);
    }

    [AvaloniaFact]
    public void The_centre_menu_ends_with_Edit_and_Clear_and_has_them_without_an_application_list()
    {
        var (e, _, _, _) = Editor();
        var menu = new MenuFlyout();
        RingActionMenu.FillCentre(menu, e);
        var items = menu.Items.OfType<MenuItem>().ToList();
        Assert.Equal("Search tool or action", items[0].Header);
        Assert.Equal(new object?[] { "Edit…", "Clear" }, items.TakeLast(2).Select(i => i.Header).ToArray());

        var (plain, _, _, _) = Editor(app: null);
        Assert.True(plain.HasCentreMenu);
        Assert.Equal("Edit or clear…", plain.CentreMenuButtonText);
        var menu2 = new MenuFlyout();
        RingActionMenu.FillCentre(menu2, plain);
        Assert.Equal(new object?[] { "Edit…", "Clear" }, menu2.Items.OfType<MenuItem>().Select(i => i.Header).ToArray());
    }

    [AvaloniaFact]
    public async Task Edit_gives_the_centre_button_what_the_full_editor_returns()
    {
        var right = new AuxBinding(AuxKind.Mouse, AuxCombo.Unbound, "Right", AuxKeyBinding.None);
        var (e, _, centres, _) = Editor(edited: right);
        await e.EditCentreAsync();
        Assert.Equal(right, centres.Last().Binding);
        Assert.False(centres.Last().NextMode);
        Assert.False(e.SwitchesModes);
    }

    [AvaloniaFact]
    public async Task Edit_cancelled_changes_nothing()
    {
        var (e, _, centres, _) = Editor(edited: null);
        await e.EditCentreAsync();
        Assert.Empty(centres);
        Assert.True(e.SwitchesModes);
    }

    [AvaloniaFact]
    public async Task Clear_makes_the_centre_button_do_nothing_and_removes_its_name()
    {
        var (e, _, centres, names) = Editor(name: "Play / Stop");
        Assert.Equal("Play / Stop", e.CentreNameText);
        await e.ClearCentreAsync();
        Assert.Equal(RingCentre.Nothing, centres.Last());
        Assert.Null(names.Last());
        Assert.Equal("", e.CentreNameText);
    }

    [AvaloniaFact]
    public async Task A_typed_name_is_kept_and_an_action_names_the_button()
    {
        var (e, _, _, names) = Editor();
        Assert.True(e.ShowCentreName);
        e.CentreNameText = "  Play   ";
        await Task.Yield();
        Assert.Equal("Play", names.Last());
        Assert.Equal("Play", e.CentreNameText);
        await e.ChooseCentreActionAsync(e.Actions!.All.Single(a => a.Name == "Undo"));
        Assert.Equal("Undo", names.Last());
        Assert.Equal("Undo", e.CentreNameText);
    }

    [AvaloniaFact]
    public void A_mode_menu_ends_with_Clear_which_empties_the_mode()
    {
        var (e, saved, _, _) = Editor();
        var row = e.Rows[1];
        var menu = new MenuFlyout();
        RingActionMenu.FillMode(menu, row);
        var clear = menu.Items.OfType<MenuItem>().Last();
        Assert.Equal("Clear", clear.Header);
        row.Clear();
        Assert.Equal("", row.Name);
        var m = saved.Last()[1];
        Assert.False(m.Clockwise.IsBound);
        Assert.False(m.CounterClockwise.IsBound);
    }
}
