using OpenTabletArtist.Domain;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Digital Groceries 19 Dec 2026 (test build 3a5): the Mapping page's Size slider did nothing with All displays.</summary>
public class MappedOutputSizeTests
{
    static Profile New() => new() { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };

    static Profile With(float w, float h, float x, float y)
    {
        var p = New();
        p.AbsoluteModeSettings = new AbsoluteModeSettings { Display = new AreaSettings { Width = w, Height = h, X = x, Y = y }, Tablet = new AreaSettings() };
        return p;
    }

    [Fact]
    public void AllDisplays_UsesTheStoredArea()
    {
        var a = new DisplayInfo(1, "", 1728, 1117, 0, 0, IsPrimary: true);
        var b = new DisplayInfo(2, "", 3840, 2160, -1000, -2160, IsPrimary: false);
        Assert.Equal((3992f, 3277f), DisplayMappingApplier.MappedOutputSize(With(3992, 3277, 1996, 1638.5f), new[] { a, b }));
    }

    [Fact]
    public void NoUsableArea_IsNull() =>
        Assert.Null(DisplayMappingApplier.MappedOutputSize(With(0, 0, 0, 0), new[] { new DisplayInfo(1, "", 1920, 1080, 0, 0, IsPrimary: true) }));
}
