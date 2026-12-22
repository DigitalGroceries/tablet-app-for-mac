using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V35 #342b (Digital Groceries 17 Dec 2026 10:22 UTC, "Yes, as shown" to Claude's mockup): the Keyboard tab of Change… and
/// Long press… offers "Show the floating keyboard" and "Keyboard settings…" under the keys.</summary>
[Collection("InWindowSheet")]   // V36 44d: sheet tests share InWindowSheet's state and the one UI thread; run them one at a time
public class OnScreenKeyboardChoiceTests
{
    [AvaloniaFact]
    public void Choosing_it_saves_the_on_screen_keyboard_and_a_key_replaces_it()
    {
        var vm = new BindingEditorViewModel(AuxBinding.Unbound, "Pen button 1 · long press");
        Assert.True(vm.ShowOnScreenKeyboard);
        Assert.False(vm.CanSave);
        vm.OnScreenKeyboardChosen = true;
        Assert.True(vm.CanSave);
        vm.Ctrl = true;   // a modifier replaces it
        Assert.False(vm.OnScreenKeyboardChosen);
        vm.Ctrl = false;
        vm.OnScreenKeyboardChosen = true;
        vm.SaveCommand.Execute(null);
        Assert.Equal(AuxBinding.OnScreenKeyboard, vm.Result);
    }

    [AvaloniaFact]
    public void It_opens_chosen_and_is_not_offered_where_only_keys_can_be_kept()
    {
        Assert.True(new BindingEditorViewModel(AuxBinding.OnScreenKeyboard, "Pen button 1").OnScreenKeyboardChosen);
        using (BindingEditorContext.KeysOnlyScope())
            Assert.False(new BindingEditorViewModel(AuxBinding.Unbound, "Ring mode 1").ShowOnScreenKeyboard);
    }

    [AvaloniaFact]
    public void Keyboard_settings_shows_only_where_the_page_can_open_them_and_opens_them()
    {
        Assert.False(new BindingEditorViewModel(AuxBinding.Unbound, "x").ShowKeyboardSettingsButton);
        bool opened = false;
        using (BindingEditorContext.KeyboardSettingsScope(() => opened = true))
        {
            var vm = new BindingEditorViewModel(AuxBinding.Unbound, "Pen button 1");
            Assert.True(vm.ShowKeyboardSettingsButton);
            var dialog = new BindingEditorDialog(vm);
            dialog.Show(); Dispatcher.UIThread.RunJobs();
            var choice = dialog.FindControl<RadioButton>("OnScreenKeyboardChoice")!;
            var button = dialog.FindControl<Button>("KeyboardSettingsButton")!;
            Assert.True(choice.IsEffectivelyVisible && button.IsEffectivelyVisible);
            vm.OpenKeyboardSettingsCommand.Execute(null);
            Assert.True(opened);
            dialog.Close();
        }
    }

    /// <summary>V35 #354 (test build 2): a real click comes from the Mac's event loop, outside the page's scope, where the
    /// AsyncLocal action is empty. The button must still open the Keyboard settings: the window keeps the action when made.</summary>
    [AvaloniaFact]
    public void Keyboard_settings_opens_them_when_clicked_after_the_page_scope_ended()
    {
        bool opened = false;
        BindingEditorViewModel vm;
        BindingEditorDialog dialog;
        using (BindingEditorContext.KeyboardSettingsScope(() => opened = true))
        {
            vm = new BindingEditorViewModel(AuxBinding.Unbound, "Pen button 1");
            dialog = new BindingEditorDialog(vm);
        }
        Assert.Null(BindingEditorContext.OpenKeyboardSettings);   // as on a real click
        dialog.Show(); Dispatcher.UIThread.RunJobs();
        var button = dialog.FindControl<Button>("KeyboardSettingsButton")!;
        Assert.True(button.IsEffectivelyVisible);
        button.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(opened);
        dialog.Close();
    }
}
