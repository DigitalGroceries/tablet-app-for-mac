using System.Linq;
using Newtonsoft.Json;
using OpenTabletArtist.Domain;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V35 #342 (jhalmos, Reddit): a pen button's second action on a double press.</summary>
public class PenDoublePressTests
{
    private static BindingSettings ThreeButtons() => new()
    {
        PenButtons = new PluginSettingStoreCollection(Enumerable.Repeat((PluginSettingStore)null!, 3)),
    };

    private static readonly AuxBinding Undo = new(AuxKind.Keyboard, new AuxCombo(false, false, false, "Z", true), AuxKeyBinding.None, AuxKeyBinding.None);

    [Fact]
    public void Off_by_default_and_old_files_have_no_list()
    {
        var b = ThreeButtons();
        Assert.Null(b.PenButtonDoublePress);
        Assert.Equal(AuxKind.None, PenDoublePress.Read(b, 0).Kind);
        Assert.DoesNotContain("PenButtonDoublePress", JsonConvert.SerializeObject(b));
    }

    [Fact]
    public void A_second_action_is_kept_for_its_own_button_only_and_read_back()
    {
        var b = ThreeButtons();
        PenDoublePress.Write(b, 1, Undo);
        Assert.Equal(3, b.PenButtonDoublePress!.Count);
        Assert.Equal(Undo.Combo, PenDoublePress.Read(b, 1).Combo);
        Assert.False(PenDoublePress.Read(b, 0).IsBound);
        Assert.Null(b.PenButtons[1]);   // the button's own action is untouched

        var back = JsonConvert.DeserializeObject<BindingSettings>(JsonConvert.SerializeObject(b))!;
        Assert.Equal(Undo.Combo, PenDoublePress.Read(back, 1).Combo);
    }

    [Fact]
    public void Turning_the_last_one_off_removes_the_list()
    {
        var b = ThreeButtons();
        PenDoublePress.Write(b, 2, AuxBinding.OpenApp("/Applications/Safari.app"));
        PenDoublePress.Write(b, 2, AuxBinding.Unbound);
        Assert.Null(b.PenButtonDoublePress);
    }

    [Fact]
    public void A_button_that_does_not_exist_is_ignored()
    {
        var b = ThreeButtons();
        PenDoublePress.Write(b, 5, Undo);
        Assert.Null(b.PenButtonDoublePress);
        Assert.False(PenDoublePress.Read(b, 5).IsBound);
    }

    [Fact]
    public void The_radial_menu_button_offers_a_double_press_too() =>   // V35 #342b, decided with Grok Bot 17 Dec 2026
        Assert.True(PenDoublePress.Offered(AuxKeyBinding.MakeBinding(AuxBinding.RadialMenu(null))));

    [Fact]
    public void The_switch_Off_keeps_the_action()   // V35 #342b
    {
        var b = new BindingSettings { PenButtons = new PluginSettingStoreCollection { null, null } };
        PenDoublePress.Write(b, 1, AuxBinding.OnScreenKeyboard, on: true);
        Assert.True(PenDoublePress.IsOn(b, 1));
        Assert.True(PenDoublePress.SetOn(b, 1, false));
        Assert.False(PenDoublePress.IsOn(b, 1));
        Assert.Equal(AuxKind.OnScreenKeyboard, PenDoublePress.Read(b, 1).Kind);
        Assert.False(PenDoublePress.SetOn(b, 0, true));   // nothing chosen yet
    }

    [Fact]
    public void Extra_pens_keep_their_double_press()
    {
        var pen = ThreeButtons();
        PenDoublePress.Write(pen, 0, Undo);
        var target = ThreeButtons();
        PenBindings.Overlay(target, pen);
        Assert.Equal(Undo.Combo, PenDoublePress.Read(target, 0).Combo);
    }
}
