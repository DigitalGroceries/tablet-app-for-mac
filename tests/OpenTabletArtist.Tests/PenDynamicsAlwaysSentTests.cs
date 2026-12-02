using System.Linq;
using OpenTabletArtist.Services;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V32 (GitHub #129, zsoltmar's report file of 1 Dec 2026): his Cintiq 27QHD profile had the radial menu and calibration
/// filters but not Pen Dynamics, which is also what tells the app which pen is near - so his second pen (Art Pen) never got a
/// tile though both pens sent their tool reports. Every settings send now carries the filter, enabled.</summary>
public class PenDynamicsAlwaysSentTests
{
    [Fact]
    public void A_profile_without_pen_dynamics_gets_it_on_the_way_to_the_driver()
    {
        var profile = new Profile
        {
            Tablet = "Wacom Cintiq 27QHD (DTH-2700)",
            OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)),
            Filters = new PluginSettingStoreCollection
            {
                new PluginSettingStore("OpenTabletArtist.Dynamics.RadialMenuFilter") { Enable = true },
                new PluginSettingStore("OpenTabletArtist.Dynamics.CalibrationFilter") { Enable = true },
            },
        };
        var settings = new Settings { Profiles = new ProfileCollection { profile } };
        Assert.DoesNotContain(profile.Filters, f => f.Path == PressureCurveProfile.FilterTypeName);

        OtaSettingsPolicy.Prepare(settings, ownedDaemon: false);

        var store = profile.Filters.Single(f => f.Path == PressureCurveProfile.FilterTypeName);
        Assert.True(store.Enable);
    }
}
