using OpenTabletArtist.Domain;
using Xunit;
using DomainOpenApp = OpenTabletArtist.Domain.OpenAppBinding;
using PluginOpenApp = OpenTabletArtist.Dynamics.OpenAppBinding;

namespace OpenTabletArtist.Tests;

/// <summary>V35 #343 (jhalmos, Reddit): an ExpressKey, the ring's centre button or a pen button opens an app.</summary>
public class OpenAppBindingTests
{
    private const string Photoshop = "/Applications/Adobe Photoshop 2026/Adobe Photoshop 2026.app";

    [Fact]
    public void An_app_binding_is_stored_and_read_back_unchanged()
    {
        var store = AuxKeyBinding.MakeBinding(AuxBinding.OpenApp(Photoshop));
        Assert.NotNull(store);
        Assert.Equal(DomainOpenApp.BindingTypeName, store!.Path);
        var back = AuxKeyBinding.ReadBinding(store);
        Assert.Equal(AuxKind.OpenApp, back!.Kind);
        Assert.Equal(Photoshop, back.App);
        Assert.True(back.IsBound);
    }

    [Fact]
    public void A_bundle_id_is_kept_as_it_is()
    {
        var back = AuxKeyBinding.ReadBinding(AuxKeyBinding.MakeBinding(AuxBinding.OpenApp("com.apple.Safari")));
        Assert.Equal("com.apple.Safari", back!.App);
        Assert.Equal("com.apple.Safari", DomainOpenApp.AppName("com.apple.Safari"));
    }

    [Fact]
    public void No_app_means_nothing_is_stored_and_the_key_is_not_bound()
    {
        Assert.Null(AuxKeyBinding.MakeBinding(AuxBinding.OpenApp("")));
        Assert.False(AuxBinding.OpenApp(" ").IsBound);
    }

    [Theory]
    [InlineData(Photoshop, "Adobe Photoshop 2026")]
    [InlineData("/Applications/Safari.app/", "Safari")]
    [InlineData("/System/Applications/Calculator.app", "Calculator")]
    public void The_app_shows_by_its_name(string app, string name)
    {
        Assert.Equal(name, DomainOpenApp.AppName(app));
        Assert.Equal("Open " + name, DomainOpenApp.Describe(app));
    }

    [Theory]
    [InlineData(Photoshop, "-a")]
    [InlineData("/Applications/Safari.app/", "-a")]
    [InlineData("com.apple.Safari", "-b")]
    public void The_plugin_opens_a_path_with_dash_a_and_a_bundle_id_with_dash_b(string app, string flag)
    {
        var args = PluginOpenApp.OpenArguments(app);
        Assert.NotNull(args);
        Assert.Equal(new[] { flag, app.Trim() }, args);
    }

    [Fact]
    public void The_Touch_Ring_centre_button_keeps_an_app_and_reads_it_back()
    {
        var wheel = new OpenTabletDriver.Desktop.Profiles.WheelBindingSettings
        {
            WheelButtons = new OpenTabletDriver.Desktop.Reflection.PluginSettingStoreCollection(
                new[] { AuxKeyBinding.MakeBinding(AuxBinding.OpenApp(Photoshop))! }),
        };
        var centre = RingModeBinding.ReadCentre(wheel);
        Assert.False(centre.NextMode);
        Assert.Null(centre.Other);
        Assert.Equal(AuxKind.OpenApp, centre.Binding.Kind);
        Assert.Equal(Photoshop, centre.Binding.App);
    }

    [Fact]
    public void The_plugin_opens_nothing_without_an_app() =>
        Assert.Null(PluginOpenApp.OpenArguments("  "));
}
