using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OtdInterop;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Version 35, 3a7 test finding A15b (Digital Groceries, 19 Dec 2026: "The proportion sqare does not refresh until force
/// proportions is clicked and then unclicked"): with All displays and Force proportions off, the Size slider used to bring
/// the screens' shape back. It now scales the whole tablet's shape.</summary>
[Collection(DisplayEnumeratorCollection.Name)]
public class SizeSliderForceProportionsTests
{
    private sealed class FixedDisplays(params DisplayInfo[] displays) : IDisplayEnumerator
    {
        public System.Collections.Generic.IReadOnlyList<DisplayInfo> Enumerate() => displays;
    }

    [Theory]
    [InlineData("0", 78.74, 49.21)]    // off: half of the whole tablet (157.48 x 98.43), its own shape
    [InlineData("1", 62.95, 49.21)]    // on: half of the largest area with the screens' shape
    public async Task The_size_slider_keeps_the_force_proportions_choice(string force, double width, double height)
    {
        var displays = new[]
        {
            new DisplayInfo(1, "Laptop", 1496, 967, 0, 0, true),
            new DisplayInfo(2, "TV", 3360, 1890, 337, -1923, false),
        };
        DisplayEnumerator.Use(new FixedDisplays(displays));
        try
        {
            string tablet = "Size Slider Tablet " + force;
            var settings = new Settings { Profiles = new ProfileCollection { new Profile
            {
                OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)),
                Tablet = tablet,
                AbsoluteModeSettings = new AbsoluteModeSettings
                {
                    Display = new AreaSettings(),
                    Tablet = new AreaSettings { Width = 157.48f, Height = 98.425f, X = 78.74f, Y = 49.2125f },
                },
            } } };
            var profile = settings.Profiles.First();
            AppSettings.Set($"MapAllDisplays:{tablet}", "1");
            AppSettings.Set("AllDisplaysForceProportions", force);
            DisplayMappingApplier.ApplyAllDisplays(profile, (157.48f, 98.425f), displays, force == "1");

            var device = new FakeDeviceData();
            device.Digitizers[tablet] = (157.48f, 98.425f);
            var vm = new TabletDetailViewModel(profile, settings,
                applyAction: _ => Task.FromResult(SettingsApplyOutcome.Live),
                isDetected: () => true, deviceData: device);
            Assert.True(vm.IsAllDisplaysMapped);

            vm.ActiveAreaSizePercent = 50;
            var t = profile.AbsoluteModeSettings!.Tablet;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 5000 && System.Math.Abs(t.Height - height) > 0.2) await Task.Delay(50);

            Assert.Equal(width, t.Width, 0.2);
            Assert.Equal(height, t.Height, 0.2);
        }
        finally
        {
            DisplayEnumerator.Use(null);
            AppSettings.Set("AllDisplaysForceProportions", "1");
        }
    }
}
