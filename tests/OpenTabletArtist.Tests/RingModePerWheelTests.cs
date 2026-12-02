using System;
using System.Linq;
using System.IO;
using OpenTabletArtist.Dynamics;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 #267 (Digital Groceries, 2 Dec 2026: Dial 1 / Dial 2, "they each have to remember separate settings"; Wacom: each dial's
/// own "Dial toggle"): every wheel keeps its own mode, and settings from before Version 33 (no Wheel) work exactly as before.</summary>
[Collection("RingModeStatics")]
public class RingModePerWheelTests : IDisposable
{
    private readonly string _path = RingModeState.StateFilePath;

    public RingModePerWheelTests()
    {
        RingModeState.StateFilePath = Path.Combine(Path.GetTempPath(), "ota-wheel-" + Guid.NewGuid().ToString("N"), "ring-mode");
        RingModeState.SetCount(0, 4); RingModeState.SetCount(1, 4); RingModeState.Reset();
    }

    public void Dispose() { RingModeState.Reset(); RingModeState.SetCount(0, 4); RingModeState.SetCount(1, 4); RingModeState.StateFilePath = _path; }

    [Fact]
    public void Each_dial_toggle_steps_only_its_own_dial()
    {
        var dial1 = new RingModeNextBinding { ModeCount = 3, ModeNames = "Rotate|Zoom|Size", Wheel = 0 };
        var dial2 = new RingModeNextBinding { ModeCount = 2, ModeNames = "Scroll|Brush", Wheel = 1 };
        dial2.Press(null!, null!);
        Assert.Equal(0, RingModeState.CurrentOf(0));
        Assert.Equal(1, RingModeState.CurrentOf(1));
        dial1.Press(null!, null!); dial1.Press(null!, null!);
        Assert.Equal(2, RingModeState.CurrentOf(0));
        Assert.Equal(1, RingModeState.CurrentOf(1));
        dial2.Press(null!, null!);                                 // 2 modes: wraps back to the first
        Assert.Equal(0, RingModeState.CurrentOf(1));
        Assert.Equal(2, RingModeState.CurrentOf(0));
    }

    [Fact]
    public void A_turn_follows_its_own_wheels_mode()
    {
        var turn2 = new RingModeTurnBinding { Wheel = 1 };
        new RingModeNextBinding { ModeCount = 4, Wheel = 1 }.Press(null!, null!);
        Assert.Equal(1, RingModeState.CurrentOf(turn2.Wheel));
        Assert.Equal(0, RingModeState.Current);                    // wheel 0 untouched
    }

    [Fact]
    public void Old_settings_without_a_wheel_are_wheel_0_and_write_the_same_file_as_Version_32()
    {
        var old = new RingModeNextBinding { ModeCount = 4, ModeNames = "Rotate|Zoom|Size|Hardness" };
        Assert.Equal(0, old.Wheel);
        old.Press(null!, null!);
        Assert.Equal(1, RingModeState.Current);
        Assert.Equal("2 4\nZoom\n", File.ReadAllText(RingModeState.StateFilePath));
        new RingModeNextBinding { ModeCount = 4, ModeNames = "A|B", Wheel = 1 }.Press(null!, null!);
        Assert.Equal("2 4\nB\nwheel 1\n", File.ReadAllText(RingModeState.StateFilePath));
    }
}

/// <summary>V33 #267: the app writes each wheel's number into its own mode stores just before the settings go to the driver.</summary>
public class StampWheelsTests
{
    [Fact]
    public void Each_wheels_turns_and_next_get_its_number_and_wheel_0_gets_none()
    {
        var b = new OpenTabletDriver.Desktop.Profiles.BindingSettings();
        for (int i = 0; i < 2; i++)
        {
            var w = new OpenTabletDriver.Desktop.Profiles.WheelBindingSettings();
            OpenTabletArtist.Domain.RingModeBinding.Apply(w.WithButton(), OpenTabletArtist.Domain.RingModeBinding.Defaults);
            b.WheelBindings.Add(w);
        }
        OpenTabletArtist.Domain.RingModeBinding.StampWheels(b);
        static object? WheelOf(OpenTabletDriver.Desktop.Reflection.PluginSettingStore? s) =>
            s?.Settings.FirstOrDefault(x => x.Property == "Wheel")?.GetValue<int>();
        Assert.Null(WheelOf(b.WheelBindings[0].ClockwiseRotation));
        Assert.Null(WheelOf(b.WheelBindings[0].WheelButtons[0]));
        Assert.Equal(1, WheelOf(b.WheelBindings[1].ClockwiseRotation));
        Assert.Equal(1, WheelOf(b.WheelBindings[1].CounterClockwiseRotation));
        Assert.Equal(1, WheelOf(b.WheelBindings[1].WheelButtons[0]));
        OpenTabletArtist.Domain.RingModeBinding.StampWheels(b);   // twice is the same
        Assert.Single(b.WheelBindings[1].ClockwiseRotation!.Settings, x => x.Property == "Wheel");
    }
}

internal static class WheelTestExtensions
{
    /// <summary>A wheel with one centre button slot, like a Touch Ring.</summary>
    public static OpenTabletDriver.Desktop.Profiles.WheelBindingSettings WithButton(this OpenTabletDriver.Desktop.Profiles.WheelBindingSettings w)
    {
        w.WheelButtons = new OpenTabletDriver.Desktop.Reflection.PluginSettingStoreCollection(new[] { (OpenTabletDriver.Desktop.Reflection.PluginSettingStore)null! });
        return w;
    }
}
