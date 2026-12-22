using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V35 #343 (jhalmos, Reddit): the binding editor's App tab chooses an app for a key or pen button.</summary>
[Collection("InWindowSheet")]   // V36 44d: sheet tests share InWindowSheet's state and the one UI thread; run them one at a time
public class OpenAppTabTests
{
    private const string Safari = "/Applications/Safari.app";

    [AvaloniaFact]
    public void Choosing_an_app_lets_it_be_saved_and_it_opens_on_the_App_tab_again()
    {
        var vm = new BindingEditorViewModel(AuxBinding.Unbound, "ExpressKey 1") { PickApp = () => Task.FromResult<string?>(Safari) };
        vm.SelectedTabIndex = BindingEditorViewModel.AppTab;
        Assert.True(vm.ShowAppTab);
        Assert.False(vm.CanSave);                       // no app chosen yet
        vm.ChooseAppCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Safari, vm.AppPath);
        Assert.Equal("Safari", vm.AppChoice);
        Assert.True(vm.SaveCommand.CanExecute(null));
        vm.SaveCommand.Execute(null);
        Assert.Equal(AuxKind.OpenApp, vm.Result!.Kind);
        Assert.Equal(Safari, vm.Result.App);

        var again = new BindingEditorViewModel(vm.Result, "ExpressKey 1");
        Assert.Equal(BindingEditorViewModel.AppTab, again.SelectedTabIndex);
        Assert.True(again.IsAppTab);
        Assert.Equal("Safari", again.AppChoice);
    }

    [AvaloniaFact]
    public void Cancelling_the_picker_keeps_the_app_that_was_there()
    {
        var vm = new BindingEditorViewModel(AuxBinding.OpenApp(Safari), "Pen button 1") { PickApp = () => Task.FromResult<string?>(null) };
        vm.ChooseAppCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Safari, vm.AppPath);
    }

    [AvaloniaFact]
    public void The_App_tab_is_not_offered_where_only_keys_can_be_kept()
    {
        using (BindingEditorContext.KeysOnlyScope())
            Assert.False(new BindingEditorViewModel(AuxBinding.Unbound, "Ring mode 1").ShowAppTab);
    }

    [AvaloniaFact]
    public void The_dialog_shows_the_App_tab_with_its_Choose_app_button()
    {
        var vm = new BindingEditorViewModel(AuxBinding.OpenApp(Safari), "ExpressKey 2");
        var dialog = new BindingEditorDialog(vm);
        dialog.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); dialog.UpdateLayout(); }
        Assert.True(dialog.FindControl<RadioButton>("AppTabButton")!.IsEffectivelyVisible);
        Assert.True(dialog.FindControl<Button>("ChooseAppButton")!.IsEffectivelyVisible);
        Assert.Equal("Safari", dialog.FindControl<TextBlock>("AppChoice")!.Text);
        dialog.Close();
    }
}
