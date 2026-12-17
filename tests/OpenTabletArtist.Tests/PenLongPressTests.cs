using System.Linq;
using Newtonsoft.Json;
using OpenTabletArtist.Domain;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V35 #342b (Digital Groceries' own mockup, 17 Dec 2026): a pen button's second action on a long press, with an Off/On switch.</summary>
public class PenLongPressTests
{
    private static BindingSettings Buttons(params PluginSettingStore?[] stores) => new()
    {
        PenButtons = new PluginSettingStoreCollection(stores.Select(s => s!)),
    };

    [Fact]
    public void Off_by_default_and_old_files_have_no_list()
    {
        var b = Buttons(null, null);
        Assert.Null(b.PenButtonLongPress);
        var (action, on) = PenLongPress.Read(b, 0);
        Assert.False(action.IsBound);
        Assert.False(on);
    }

    [Fact]
    public void The_older_hold_for_keyboard_reads_as_Long_press_On_with_the_keyboard()
    {
        var b = Buttons(HoldKeyboardBinding.Make(), null);
        var (action, on) = PenLongPress.Read(b, 0);
        Assert.Equal(AuxKind.OnScreenKeyboard, action.Kind);
        Assert.True(on);
        Assert.Null(b.PenButtonLongPress);   // reading changes nothing
    }

    [Fact]
    public void Normalize_turns_the_older_binding_into_its_click_plus_a_long_press()
    {
        var b = Buttons(HoldKeyboardBinding.Make(), null);
        PenLongPress.Normalize(b, 0);
        Assert.Equal(AuxKind.Mouse, AuxKeyBinding.ReadBinding(b.PenButtons[0])!.Kind);
        Assert.Equal("Right", AuxKeyBinding.ReadBinding(b.PenButtons[0])!.MouseButton);
        Assert.True(OnScreenKeyboardBinding.Is(b.PenButtonLongPress![0]));
        Assert.True(b.PenButtonLongPress![0]!.Enable);
        Assert.Equal((AuxBinding.OnScreenKeyboard, true), PenLongPress.Read(b, 0));
    }

    [Fact]
    public void Turning_the_switch_Off_keeps_the_action_and_the_driver_skips_it()
    {
        var b = Buttons(HoldKeyboardBinding.Make(), null);
        Assert.True(PenLongPress.SetOn(b, 0, false));
        var (action, on) = PenLongPress.Read(b, 0);
        Assert.Equal(AuxKind.OnScreenKeyboard, action.Kind);
        Assert.False(on);
        Assert.False(b.PenButtonLongPress![0]!.Enable);   // the daemon wraps only enabled stores
        Assert.False(HoldKeyboardBinding.Is(b.PenButtons[0]));   // no hidden hold left in the button itself
        Assert.True(PenLongPress.SetOn(b, 0, true));
        Assert.True(PenLongPress.Read(b, 0).On);
    }

    [Fact]
    public void Nothing_to_turn_On_without_an_action()
    {
        var b = Buttons(null, null);
        Assert.False(PenLongPress.SetOn(b, 1, true));
        Assert.Null(b.PenButtonLongPress);
    }

    [Fact]
    public void Clearing_the_last_one_writes_no_list_and_it_survives_a_save()
    {
        var b = Buttons(null, null);
        PenLongPress.Write(b, 1, AuxBinding.OpenApp("/Applications/Safari.app"), on: true);
        var back = JsonConvert.DeserializeObject<BindingSettings>(JsonConvert.SerializeObject(b))!;
        Assert.Equal("/Applications/Safari.app", PenLongPress.Read(back, 1).Action.App);
        Assert.True(PenLongPress.Read(back, 1).On);
        PenLongPress.Write(b, 1, AuxBinding.Unbound, on: false);
        Assert.Null(b.PenButtonLongPress);
        Assert.DoesNotContain("PenButtonLongPress", JsonConvert.SerializeObject(b));
    }

    [Fact]
    public void The_on_screen_keyboard_is_an_action_of_its_own()
    {
        var store = AuxKeyBinding.MakeBinding(AuxBinding.OnScreenKeyboard)!;
        Assert.Equal(OnScreenKeyboardBinding.BindingTypeName, store.Path);
        Assert.Equal(AuxBinding.OnScreenKeyboard, AuxKeyBinding.ReadBinding(store));
        Assert.Equal("On-screen keyboard", AuxKeyBinding.Describe(AuxBinding.OnScreenKeyboard));
    }
}
