using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 #305 (Digital Groceries 3 Dec 2026: "The radial menu needs to have the same options to get assigned program specific commands
/// (Logic, Reaper and so on) like the expresskeys."): each slice gets the application's actions and "Search tool or action".</summary>
public class RadialSliceActionsTests
{
    static void Settle(Window w) { for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }

    [AvaloniaFact]
    public void A_slice_takes_an_application_action_from_a_menu_that_opens_full()
    {
        _ = new ThemeViewModel();
        var logic = AppActions.For("com.apple.logic10")!;
        var vm = new RadialMenuEditorViewModel(null, "Radial menu", logic);
        var dialog = new RadialMenuEditorDialog(vm) { Width = 1000, Height = 850 };
        dialog.Show();
        Settle(dialog);
        var button = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RadialSliceActionsButton");
        Assert.True(button.IsEffectivelyVisible);
        Assert.Equal("Logic Pro actions…", button.Content);

        var p = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), dialog)!.Value;
        dialog.MouseDown(p, MouseButton.Left); dialog.MouseUp(p, MouseButton.Left);
        Settle(dialog);
        var menu = Assert.IsType<MenuFlyout>(RingActionMenu.LastOpened);
        Assert.True(menu.IsOpen);
        Assert.Equal("Search tool or action", ((MenuItem)menu.Items[0]!).Header);
        var shown = menu.Popup.Child!.GetVisualDescendants().OfType<MenuItem>().Count(m => m.IsEffectivelyVisible);
        Assert.True(menu.Popup.Child.Bounds.Width > 100 && shown > 2, $"presenter {menu.Popup.Child.Bounds}, {shown} items shown");

        var play = logic.All.Single(a => a.Name == "Play / Stop");
        var item = menu.Items.OfType<MenuItem>().SelectMany(g => g.Items.OfType<MenuItem>()).Single(i => ReferenceEquals(i.Tag, play));
        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Settle(dialog);
        Assert.Equal("Play / Stop", vm.SliceLabel);
        Assert.True(vm.IsKeys);
        Assert.Equal(AuxKeyBinding.DescribeCombo(play.Combo), vm.KeysText);
        dialog.Close();
    }

    [AvaloniaFact]
    public void With_All_chosen_there_is_no_actions_button()
    {
        _ = new ThemeViewModel();
        var vm = new RadialMenuEditorViewModel(null, "Radial menu");
        var dialog = new RadialMenuEditorDialog(vm) { Width = 1000, Height = 850 };
        dialog.Show();
        Settle(dialog);
        Assert.False(dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RadialSliceActionsButton").IsEffectivelyVisible);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task An_ExpressKeys_editor_carries_its_applications_actions_to_the_radial_menu()
    {
        var logic = AppActions.For("com.apple.logic10")!;
        AppActionList? seen = null;
        var key = new ButtonBinding(0, AuxBinding.Unbound, false, "", true, (_, _) => Task.CompletedTask,
            editBinding: (_, _) => { seen = BindingEditorContext.AppActions; return Task.FromResult<AuxBinding?>(null); }, actions: logic);
        await key.EditCommand.ExecuteAsync(null);
        Assert.Same(logic, seen);
        Assert.Null(BindingEditorContext.AppActions);   // the scope ends with the editor
    }

    /// <summary>Build 10 (Digital Groceries 3 Dec 2026: the Pen page's radial menu picture "doesnt change when I change to another application with
    /// different radial menu functions saved"): built for an application, the picture shows that application's own slices, and what it
    /// would save is still the whole shared menu, unchanged.</summary>
    [AvaloniaFact]
    public void The_picture_for_an_application_shows_its_own_slices_and_keeps_the_shared_menu()
    {
        _ = new ThemeViewModel();
        var logic = AppActions.For("com.apple.logic10")!;
        var key = RadialMenuEditorViewModel.KeyFor(logic)!;
        var menu = RadialMenuDefaults.Create(OpenTabletArtist.Services.Localizer.Te);
        var allLabel = menu.Slices[0].Label;
        menu.Slices[0].PerApp = new System.Collections.Generic.Dictionary<string, RadialSlice> { [key] = new RadialSlice { Label = "Play / Stop" } };
        var json = RadialMenuJson.Serialize(menu);

        var forLogic = new RadialMenuEditorViewModel(json, "Radial menu", logic);
        Assert.Equal("Play / Stop", forLogic.SliceLabel);
        Assert.Equal(RadialMenuJson.Serialize(RadialMenuJson.Parse(json)), RadialMenuJson.Serialize(RadialMenuJson.Parse(forLogic.CurrentJson())));

        var forAll = new RadialMenuEditorViewModel(json, "Radial menu");
        Assert.Equal(allLabel, forAll.SliceLabel);
    }
}
