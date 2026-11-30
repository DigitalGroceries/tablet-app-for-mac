using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Version 31 (GitHub issue #126): a switch in the Change window turns Move pen to scroll the other way round.
/// The driver already knew the setting ("Invert"); the window had no way to set it.</summary>
public class PenScrollReverseTests
{
    [Theory, InlineData(false), InlineData(true)]
    public void The_direction_is_written_into_the_binding_and_read_back(bool reversed)
    {
        var binding = new AuxBinding(AuxKind.Scroll, AuxCombo.Unbound, AuxKeyBinding.None, PenScrollBinding.ScrollValue, 40, GestureInvert: reversed);
        var store = AuxKeyBinding.MakeBinding(binding);
        Assert.True(PenScrollBinding.Is(store));
        Assert.Equal(reversed, PenScrollBinding.ReadInvert(store));
        Assert.Equal(40, PenScrollBinding.ReadSpeed(store));
        var back = AuxKeyBinding.ReadBinding(store);
        Assert.Equal(binding, back);
    }

    [Fact]
    public void A_binding_from_an_older_version_reads_as_not_reversed()
    {
        var store = PenScrollBinding.Make();
        foreach (var old in System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(store.Settings, s => s.Property == "Invert"))) store.Settings.Remove(old);
        Assert.False(PenScrollBinding.ReadInvert(store));
        Assert.False(AuxKeyBinding.ReadBinding(store)!.GestureInvert);
    }

    [Fact]
    public void The_Change_window_shows_the_switch_for_Move_pen_to_scroll_only_and_saves_it()
    {
        var start = new AuxBinding(AuxKind.Scroll, AuxCombo.Unbound, AuxKeyBinding.None, PenScrollBinding.ScrollValue, 50, GestureInvert: true);
        var vm = new BindingEditorViewModel(start, "Button 2");
        Assert.True(vm.ShowGestureInvert);
        Assert.True(vm.GestureInvert);
        vm.GestureInvert = false;
        vm.SaveCommand.Execute(null);
        Assert.False(vm.Result!.GestureInvert);

        vm.GestureInvert = true;
        vm.SelectedScroll = PenZoomBinding.ZoomValue;
        Assert.False(vm.ShowGestureInvert);
        vm.SaveCommand.Execute(null);
        Assert.False(vm.Result!.GestureInvert);   // zooming is never saved as reversed by this switch
    }
}
