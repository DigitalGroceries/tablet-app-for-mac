using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 36 (user Mark, 22 Dec 2026: the Touch Ring pop-up is "kinda large" on a 27-inch screen; Digital Groceries: "C: add the size AND
/// TRANSPARENCY choice"; picture approved: Small = half the width and height). Defaults keep today's look.</summary>
[Collection("ScreenMasksAlone")]
public class RingPopupLookTests
{
    [Fact]
    public void Defaults_are_todays_look()
    {
        AppSettings.Remove(RingPopupLook.SizeKey); AppSettings.Remove(RingPopupLook.TransparencyKey);
        Assert.Equal(2, RingPopupLook.Size);
        Assert.Equal(1.0, RingPopupLook.Factor(RingPopupLook.Size));
        Assert.Equal(RingModeHud.ContentOpacity, RingPopupLook.Opacity, 3);
    }

    [Fact]
    public void Small_is_half_the_width_and_height_Medium_half_the_area()
    {
        Assert.Equal(0.5, RingPopupLook.Factor(0));
        Assert.Equal(0.5, RingPopupLook.Factor(1) * RingPopupLook.Factor(1), 3);
    }

    [Fact]
    public void Transparency_is_kept_readable()
    {
        try
        {
            RingPopupLook.Transparency = 95;
            Assert.Equal(RingPopupLook.MaxTransparency, RingPopupLook.Transparency);
            RingPopupLook.Transparency = 30;
            Assert.Equal(0.70, RingPopupLook.Opacity, 3);
        }
        finally { AppSettings.Remove(RingPopupLook.SizeKey); AppSettings.Remove(RingPopupLook.TransparencyKey); }
    }
}
