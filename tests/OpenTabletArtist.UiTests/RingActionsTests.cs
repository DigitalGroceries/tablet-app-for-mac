using Avalonia.LogicalTree;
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

/// <summary>V33 #303 (Digital Groceries 3 Dec 2026: "The Touch Ring Centre Toggle button and the Touch ring should have the same
/// functionality as the ExpressKeys so any app can be easily setup the same way."): a ring mode and the centre button get the
/// application's actions and "Search tool or action".</summary>
public class RingActionsTests
{
    private static (RingModesEditor Editor, List<IReadOnlyList<RingMode>> Saved, List<RingCentre> Centres) Editor()
    {
        var saved = new List<IReadOnlyList<RingMode>>();
        var centres = new List<RingCentre>();
        var e = new RingModesEditor(0, RingModeBinding.Defaults, true, true, true, null, null, m => { saved.Add(m); return Task.CompletedTask; },
            setCentre: (c, m) => { centres.Add(c); return Task.FromResult(true); })
        { Actions = AppActions.For("com.adobe.Photoshop") };
        return (e, saved, centres);
    }

    [AvaloniaFact]
    public void PickingAPair_SetsBothDirections_AndNamesTheMode()
    {
        var (e, saved, _) = Editor();
        var row = e.Rows[2];
        Assert.True(row.HasActions);
        Assert.Equal("Photoshop actions…", row.ActionsButtonText);
        var pair = ActionPairs.For(e.Actions).Single(p => p.Name == "Brush Size");
        row.ChoosePair(pair);
        Assert.Equal("Brush Size", row.Name);
        var m = saved.Last()[2];
        Assert.Equal("Brush Size", m.Name);
        Assert.Equal(new AuxCombo(false, false, false, "RightBracket"), m.Clockwise);
        Assert.Equal(new AuxCombo(false, false, false, "LeftBracket"), m.CounterClockwise);
        Assert.True(m.Enabled);
    }

    [AvaloniaFact]
    public void TheModeMenu_StartsWithSearch_ThenPairsByGroup()
    {
        var (e, _, _) = Editor();
        var menu = new MenuFlyout();
        RingActionMenu.FillMode(menu, e.Rows[0]);
        var first = Assert.IsType<MenuItem>(menu.Items[0]);
        Assert.Equal("Search tool or action", first.Header);
        var groups = menu.Items.OfType<MenuItem>().Skip(1).ToList();
        var brush = groups.Single(g => (string?)g.Header == "Brush and colours");
        Assert.Contains(brush.Items.OfType<MenuItem>(), i => i.Tag is ActionPair { Name: "Brush Size" });
    }

    [AvaloniaFact]
    public void ModeSearch_FindsPairs_InTheUsersWords()
    {
        var (e, saved, _) = Editor();
        var row = e.Rows[0];
        var pairs = ActionPairs.AsList(e.Actions!);
        var panel = KeyActionSearch.Build(pairs, a => { row.ChoosePair(ActionPairs.FromEntry(e.Actions!, a)!); return Task.CompletedTask; }, () => { });
        var found = ActionSearch.Find("bigger brush", pairs);
        Assert.Equal("Brush Size", found[0].Name);
        Assert.NotNull(panel);
    }

    [AvaloniaFact]
    public async Task TheCentreButton_TakesAnAction_AsAnExpressKeyDoes()
    {
        var (e, _, centres) = Editor();
        Assert.True(e.HasActions);
        var menu = new MenuFlyout();
        RingActionMenu.FillCentre(menu, e);
        Assert.Equal("Search tool or action", Assert.IsType<MenuItem>(menu.Items[0]).Header);
        var undo = e.Actions!.All.Single(a => a.Name == "Undo");
        await e.ChooseCentreActionAsync(undo);
        var c = centres.Last();
        Assert.False(c.NextMode);
        Assert.Equal(undo.Combo, c.Binding.Combo);
        Assert.Equal(RingModesEditor.CentreKeysIndex, e.CentreIndex);
        Assert.Equal("Undo", e.CentreActionName);                          // its green label
        await e.ChooseCentreActionAsync(e.Actions!.All.Single(a => a.Name == "Redo"));
        Assert.Equal("Redo", e.CentreActionName);
    }

    [AvaloniaFact]
    public void WithoutAnApplicationList_ThereIsNoActionsButton()
    {
        var e = new RingModesEditor(0, RingModeBinding.Defaults, true, true, true, null, null, _ => Task.CompletedTask);
        Assert.False(e.HasActions);
        Assert.False(e.Rows[0].HasActions);
    }

    /// <summary>Digital Groceries' build 6 pictures: a mode's search listed "Marker (⌥.)", "Track (Down)", "Patch (])", half of each pair.
    /// Each line now names both halves and both keys, in the search list and in the menu.</summary>
    [AvaloniaFact]
    public void A_pair_is_listed_with_both_halves_and_both_keys()
    {
        var list = AppActions.For("com.apple.logic10")!;
        var marker = ActionPairs.For(list).Single(p => p.Clockwise.Name == "Next Marker");
        var label = ActionPairs.Label(marker);
        Assert.StartsWith("Next Marker / Previous Marker   (", label);
        Assert.Contains(" / ", label[label.IndexOf('(')..]);

        var e = new RingModesEditor(0, RingModeBinding.Defaults, true, true, true, null, null, _ => Task.CompletedTask,
            setCentre: (_, _) => Task.FromResult(true)) { Actions = list };
        var menu = new MenuFlyout();
        RingActionMenu.FillMode(menu, e.Rows[0]);
        var headers = menu.Items.OfType<MenuItem>().SelectMany(g => g.Items.OfType<MenuItem>()).Select(i => (string)i.Header!).ToList();
        Assert.Contains(label, headers);

        var pairs = ActionPairs.AsList(list);
        var panel = KeyActionSearch.Build(pairs, _ => Task.CompletedTask, () => { },
            x => ActionPairs.FromEntry(list, x) is { } p ? ActionPairs.Label(p) : x.Name, q => RingActionMenu.SingleOnly(q, list));
        var w = new Window { Content = panel, Width = 600, Height = 600 };
        w.Show();
        var box = panel.GetLogicalDescendants().OfType<TextBox>().Single();
        box.Text = "marker";
        for (int i = 0; i < 6; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var lines = panel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
        Assert.Contains(label, lines);
        Assert.DoesNotContain(lines, t => t.StartsWith("Marker   ("));

        // Digital Groceries 3 Dec 2026: "if the Stop command exist anywhere in Logic let the app show text explaining" why a mode can't have it.
        // (V33 #317: with Logic's full list "Stop" now also finds real pairs, such as Play/Stop Region to / from Anchor, so a single-only word is used.)
        box.Text = "Record";
        for (int i = 0; i < 6; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var none = panel.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == KeyActionSearch.NothingName);
        Assert.True(none.IsVisible);
        Assert.Equal("\"Record\" is a single action, so a ring mode can't use it: a mode needs a pair, one action for each turning direction. The Centre button can: choose it in \"Logic Pro actions…\" beside Centre button.", none.Text);

        // Words the application has nowhere keep the usual line.
        box.Text = "zzzzqq";
        for (int i = 0; i < 6; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.StartsWith("Nothing found.", none.Text);
        w.Close();
    }
}
