using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 76 (the owner, 24 Dec 2026, asked whether the colour palette may be see-through: "Let them have the option to make it
/// transparent too"): the palette's own transparency, saved with the menu. 0 (solid) by default and for menus saved before it existed.</summary>
public class PaletteTransparencyTests
{
    [Fact]
    public void A_new_menu_and_a_menu_saved_before_have_a_solid_palette()
    {
        Assert.Equal(0, new RadialMenuDef().PaletteTransparency);
        Assert.Equal(0, RadialMenuDefaults.Create().PaletteTransparency);
        var old = RadialMenuJson.Serialize(RadialMenuDefaults.Create()).Replace("\"paletteTransparency\":0,", "").Replace(",\"paletteTransparency\":0", "");
        Assert.DoesNotContain("paletteTransparency", old);
        Assert.Equal(0, RadialMenuJson.Parse(old).PaletteTransparency);
        Assert.Equal(1.0, RadialMenuDef.OpacityFor(0), 6);
    }

    [Fact]
    public void It_is_saved_with_the_menu_kept_by_a_copy_and_held_inside_the_menus_range()
    {
        var m = RadialMenuDefaults.Create(); m.PaletteTransparency = 35; m.Transparency = 20;
        var back = RadialMenuJson.Parse(RadialMenuJson.Serialize(m));
        Assert.Equal(35, back.PaletteTransparency);
        Assert.Equal(20, back.Transparency);
        Assert.Equal(35, m.Clone().PaletteTransparency);
        m.PaletteTransparency = 500;
        Assert.Equal(RadialMenuDef.MaxTransparency, RadialMenuJson.Parse(RadialMenuJson.Serialize(m)).PaletteTransparency);
        m.PaletteTransparency = -5;
        Assert.Equal(RadialMenuDef.MinTransparency, RadialMenuJson.Parse(RadialMenuJson.Serialize(m)).PaletteTransparency);
    }

    [Fact]
    public void Editing_it_for_one_application_changes_the_one_palette_of_every_application()
    {
        var full = RadialMenuDefaults.Create();
        var edited = full.Clone(); edited.PaletteTransparency = 45;
        Assert.Equal(45, RadialMenuJson.MergeForApp(full, "com.adobe.Photoshop", edited).PaletteTransparency);
    }
}
