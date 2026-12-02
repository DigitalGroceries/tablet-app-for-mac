using System.Linq;
using OpenTabletArtist.Domain;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 #267 step 5: a 2025 Intuos Pro dial switches its four modes with the centre ExpressKey next to it (Wacom's "Dial toggle"),
/// written by the same ring-mode code through <see cref="DialToggle"/>.</summary>
public class DialToggleTests
{
    private static BindingSettings Ptk670()
    {
        var b = new BindingSettings
        {
            AuxButtons = new PluginSettingStoreCollection(Enumerable.Repeat((PluginSettingStore)null!, 10)),
            WheelBindings = new System.Collections.Generic.List<WheelBindingSettings>
            {
                new() { WheelButtons = new PluginSettingStoreCollection() },
                new() { WheelButtons = new PluginSettingStoreCollection() },
            },
        };
        return b;
    }

    [Theory]
    [InlineData(0, 10, 4)]    // dial 1: key 5
    [InlineData(1, 10, 9)]    // dial 2: key 10
    [InlineData(1, 6, null)]  // a tablet without a tenth key: no toggle key
    [InlineData(-1, 10, null)]
    public void Each_dial_has_the_centre_key_of_its_own_five(int dial, int keys, int? expected) =>
        Assert.Equal(expected, DialToggle.KeyFor(dial, keys));

    [Fact]
    public void Next_mode_puts_a_Dial_toggle_for_that_dial_on_its_key_and_writes_the_modes()
    {
        var b = Ptk670();
        Assert.True(DialToggle.ApplyLayout(b, 1, 9, RingModeBinding.Defaults, RingCentre.Next));
        var key = b.AuxButtons[9];
        Assert.Equal(RingModeBinding.NextTypeName, key.Path);
        Assert.Equal(1, RingModeBinding.WheelOf(key));
        Assert.Equal(RingModeBinding.TurnTypeName, b.WheelBindings[1].ClockwiseRotation?.Path);
        Assert.Empty(b.WheelBindings[1].WheelButtons);              // a dial still has no button of its own
        Assert.Null(b.AuxButtons[4]);                               // dial 1's key untouched
        Assert.Null(b.WheelBindings[0].ClockwiseRotation);
    }

    [Fact]
    public void Read_back_the_dial_shows_its_key_as_the_centre_and_its_modes()
    {
        var b = Ptk670();
        DialToggle.ApplyLayout(b, 0, 4, RingModeBinding.Defaults, RingCentre.Next);
        var view = DialToggle.View(b, 0, 4);
        Assert.True(RingModeBinding.CentreIsNext(view));
        Assert.True(RingModeBinding.IsModesLayout(view));
        Assert.Same(b.WheelBindings[0].ClockwiseRotation, view.ClockwiseRotation);
    }

    [Fact]
    public void A_shortcut_on_the_key_makes_the_dial_use_mode_1_only()
    {
        var b = Ptk670();
        var shortcut = new AuxBinding(AuxKind.Keyboard, new AuxCombo(false, false, false, "B"), AuxKeyBinding.None, AuxKeyBinding.None);
        DialToggle.ApplyLayout(b, 0, 4, RingModeBinding.Defaults, new RingCentre(false, shortcut));
        Assert.NotEqual(RingModeBinding.NextTypeName, b.AuxButtons[4]?.Path);
        Assert.Equal(shortcut, AuxKeyBinding.ReadBinding(b.AuxButtons[4]));
        Assert.Equal(RingModeBinding.TurnTypeName, b.WheelBindings[0].ClockwiseRotation?.Path);
        Assert.False(RingModeBinding.CentreIsNext(DialToggle.View(b, 0, 4)));
    }

    [Fact]
    public void An_unset_dial_with_an_empty_key_gets_the_factory_modes_like_an_unset_ring()
    {
        var b = Ptk670();
        Assert.True(RingModeBinding.IsUnsetRing(DialToggle.View(b, 0, 4)));
        b.AuxButtons[4] = AuxKeyBinding.MakeBinding(AuxBinding.TouchToggle)!;
        Assert.False(RingModeBinding.IsUnsetRing(DialToggle.View(b, 0, 4)));   // a key the user set keeps it
    }

    [Fact]
    public void A_ring_or_strip_is_written_as_before()
    {
        var b = new BindingSettings
        {
            AuxButtons = new PluginSettingStoreCollection(Enumerable.Repeat((PluginSettingStore)null!, 8)),
            WheelBindings = new System.Collections.Generic.List<WheelBindingSettings> { new WheelBindingSettings().WithButton() },
        };
        DialToggle.ApplyLayout(b, 0, null, RingModeBinding.Defaults, RingCentre.Next);
        Assert.Equal(RingModeBinding.NextTypeName, b.WheelBindings[0].WheelButtons[0].Path);
        Assert.All(b.AuxButtons, k => Assert.Null(k));
    }

    [Fact]
    public void The_key_reads_Dial_1_toggle_and_a_bare_one_can_still_be_made()
    {
        Assert.Equal("Dial 2 toggle", AuxKeyBinding.Describe(AuxBinding.DialToggle(1)));
        var store = AuxKeyBinding.MakeBinding(AuxBinding.DialToggle(1))!;
        Assert.Equal(RingModeBinding.NextTypeName, store.Path);
        Assert.Equal(1, RingModeBinding.WheelOf(store));
        Assert.True(AuxBinding.DialToggle(0).IsBound);
    }
}
