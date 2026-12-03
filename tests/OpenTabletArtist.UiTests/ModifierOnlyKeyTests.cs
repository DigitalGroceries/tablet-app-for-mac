using Avalonia.Headless.XUnit;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 #290 (user Michael, GitHub issue #135, 3 Dec 2026, Intuos4 Wireless: "there is no way to just add Shift, same with
/// Ctrl or Alt"): a button can be set to a modifier on its own, saved the way the factory Shift key is, and shows as that switch
/// when the editor opens again.</summary>
public class ModifierOnlyKeyTests
{
    private static BindingEditorViewModel Editor(AuxBinding start) => new(start, "Button 1");

    [AvaloniaTheory]
    [InlineData("Shift", "Shift")]
    [InlineData("Ctrl", "Control")]
    [InlineData("Alt", "Alt")]
    [InlineData("Cmd", "Application")]
    public void OneModifierAlone_CanBeSaved_AsTheDriversOwnKey(string modifier, string driverKey)
    {
        var vm = Editor(AuxBinding.Unbound);
        vm.SelectedTabIndex = BindingEditorViewModel.KeyboardTab;
        Assert.False(vm.CanSave);
        switch (modifier) { case "Shift": vm.Shift = true; break; case "Ctrl": vm.Ctrl = true; break; case "Alt": vm.Alt = true; break; default: vm.Cmd = true; break; }
        Assert.True(vm.CanSave);
        Assert.True(vm.SaveCommand.CanExecute(null));
        vm.SaveCommand.Execute(null);
        var r = vm.Result!;
        Assert.Equal(AuxKind.Keyboard, r.Kind);
        Assert.Equal(driverKey, r.Combo.Key);
        Assert.False(r.Combo.Ctrl || r.Combo.Shift || r.Combo.Alt || r.Combo.Cmd);
        // the factory Shift key is the same binding
        if (modifier == "Shift") Assert.Equal(WacomFactoryKeys.Binding(FactoryFunction.Shift)!.Combo, r.Combo);

        // opening it again shows the switch on and no key
        var again = Editor(r);
        Assert.Equal(BindingEditorViewModel.KeyboardTab, again.SelectedTabIndex);
        Assert.Null(again.SelectedKeyOption);
        Assert.Equal(modifier == "Shift", again.Shift);
        Assert.Equal(modifier == "Ctrl", again.Ctrl);
        Assert.Equal(modifier == "Alt", again.Alt);
        Assert.Equal(modifier == "Cmd", again.Cmd);
        Assert.True(again.CanSave);
    }

    [AvaloniaFact]
    public void TwoModifiers_HoldTogether()
    {
        var vm = Editor(AuxBinding.Unbound);
        vm.SelectedTabIndex = BindingEditorViewModel.KeyboardTab;
        vm.Shift = true; vm.Cmd = true;
        vm.SaveCommand.Execute(null);
        var c = vm.Result!.Combo;
        Assert.Equal("Application", c.Key);
        Assert.True(c.Shift);
        Assert.False(c.Ctrl || c.Alt || c.Cmd);
        var again = Editor(vm.Result!);
        Assert.True(again.Shift && again.Cmd);
        Assert.Null(again.SelectedKeyOption);
    }

    [AvaloniaFact]
    public void AModifierWithAKey_IsUnchanged()
    {
        var vm = Editor(AuxBinding.Unbound);
        vm.SelectedTabIndex = BindingEditorViewModel.KeyboardTab;
        vm.Cmd = true;
        vm.SelectedKeyOption = System.Linq.Enumerable.First(vm.KeyOptions, o => o.Value == "Z");
        vm.SaveCommand.Execute(null);
        Assert.Equal("Z", vm.Result!.Combo.Key);
        Assert.True(vm.Result.Combo.Cmd);
    }
}
