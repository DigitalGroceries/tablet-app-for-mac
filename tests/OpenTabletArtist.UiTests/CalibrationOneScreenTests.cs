using Avalonia.Headless.XUnit;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V32 (Digital Groceries' test, 1 Dec 2026): calibration said "Couldn't match this tablet's mapped area to a connected display.
/// Re-apply the display mapping and try again." - "I am lost". Calibration works on one whole screen; the page and the message say
/// so in plain words and say where to change it.</summary>
public class CalibrationOneScreenTests
{
    [AvaloniaFact]
    public void A_tablet_not_mapped_to_one_screen_is_told_where_to_map_it()
    {
        var vm = new TabletDetailViewModel();   // the design tablet: no display matches its mapping
        Assert.Equal(TabletDetailViewModel.CalibrationOneScreenText, vm.CalibrationDisplayText);
        Assert.Contains("one screen", TabletDetailViewModel.CalibrationOneScreenText);
        Assert.Contains("Tablet › Pen › Mapping", TabletDetailViewModel.CalibrationOneScreenText);
        Assert.DoesNotContain("Re-apply", TabletDetailViewModel.CalibrationOneScreenText);
    }
}
