using OpenTabletArtist.Domain;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 23, the window part (picture approved by Digital Groceries 23 Dec 2026): the Scroll tab's "Precision mode (finer pointer)"
/// is saved with its size and how the button works, read back the same, and puts the precision filter in the profile exactly while it is used.</summary>
public class PrecisionModeChoiceTests
{
    [Fact]
    public void The_choice_is_saved_and_read_back_with_its_size_and_toggle()
    {
        var store = AuxKeyBinding.MakeBinding(new AuxBinding(AuxKind.Scroll, AuxCombo.Unbound, AuxKeyBinding.None, PrecisionModeBinding.Value,
            PrecisionFactor: 8f, PrecisionToggle: true))!;
        Assert.True(PrecisionModeBinding.Is(store));
        Assert.Equal("OpenTabletArtist.Dynamics.PrecisionModeBinding", store.Path);
        var back = AuxKeyBinding.ReadBinding(store)!;
        Assert.Equal(AuxKind.Scroll, back.Kind);
        Assert.Equal(PrecisionModeBinding.Value, back.Scroll);
        Assert.Equal(8f, back.PrecisionFactor);
        Assert.True(back.PrecisionToggle);
        Assert.Equal("Precision mode (finer pointer)", AuxKeyBinding.Describe(back));
    }

    [Fact]
    public void Hold_is_the_default_and_the_size_is_kept_between_1_5_and_16()
    {
        var store = AuxKeyBinding.MakeScrollBinding(PrecisionModeBinding.Value, precisionFactor: 40f)!;
        Assert.Equal(16f, PrecisionModeBinding.ReadFactor(store));
        Assert.False(PrecisionModeBinding.ReadToggle(store));
        Assert.Equal(4f, PrecisionModeBinding.ReadFactor(AuxKeyBinding.MakeScrollBinding(PrecisionModeBinding.Value)!));
    }

    [Fact]
    public void The_filter_is_in_the_profile_exactly_while_a_button_uses_precision_mode()
    {
        var p = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        p.BindingSettings.AuxButtons.Add(PrecisionModeBinding.Make(4f)); p.BindingSettings.AuxButtons.Add(null);
        Assert.True(PrecisionModeBinding.SyncFilter(p));
        Assert.Single(p.Filters, f => f?.Path == PrecisionModeBinding.FilterTypeName);
        Assert.False(PrecisionModeBinding.SyncFilter(p));   // already right: nothing to change
        p.BindingSettings.AuxButtons[0] = null;
        Assert.True(PrecisionModeBinding.SyncFilter(p));
        Assert.DoesNotContain(p.Filters, f => f?.Path == PrecisionModeBinding.FilterTypeName);
    }

    [Fact]
    public void The_app_names_the_plugin_classes_the_driver_really_has()
    {
        Assert.Equal(PrecisionModeBinding.BindingTypeName, typeof(OpenTabletArtist.Dynamics.PrecisionModeBinding).FullName);
        Assert.Equal(PrecisionModeBinding.FilterTypeName, typeof(OpenTabletArtist.Dynamics.PrecisionModeFilter).FullName);
    }
}
