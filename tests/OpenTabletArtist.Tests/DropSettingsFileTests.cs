using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 #307 (Digital Groceries 3 Dec 2026: "import settings file if the settings app is dragged and dropped anywhere over the app"):
/// a dropped file that isn't a settings file changes nothing, and the backup card says so.</summary>
public class DropSettingsFileTests
{
    [Fact]
    public void A_file_that_isnt_a_settings_file_is_named_and_nothing_changes()
    {
        var vm = new BackupViewModel(() => "Wacom PTK-440");
        vm.NotASettingsFile("/Users/someone/Desktop/holiday.jpg");
        Assert.True(vm.StatusIsError);
        Assert.Equal("\"holiday.jpg\" isn't a settings file, so nothing was changed. Drop a ." + SettingsBundle.Extension + " file to import it.", vm.Status);
        Assert.False(vm.HasPreview);
    }
}
