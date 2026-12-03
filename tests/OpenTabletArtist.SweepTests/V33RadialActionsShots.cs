using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.SweepTests;

/// <summary>V33 #305 (Digital Groceries 3 Dec 2026): the radial menu editor with Logic Pro's actions on the slice, after picking Play / Stop.
/// Output: v33-radial-slice-actions.png.</summary>
public class V33RadialActionsShots
{
    [AvaloniaFact]
    public void Radial_menu_slice_with_Logic_Pro_actions()
    {
        _ = new ThemeViewModel();
        var logic = AppActions.For("com.apple.logic10")!;
        var vm = new RadialMenuEditorViewModel(null, "Radial menu", logic);
        var dialog = new RadialMenuEditorDialog(vm) { Width = 1020, Height = 850 };
        dialog.Show();
        vm.ChooseActionAsync(logic.All.Single(a => a.Name == "Play / Stop"));
        for (int i = 0; i < 10; i++) { Dispatcher.UIThread.RunJobs(); dialog.UpdateLayout(); }
        var dir = System.Environment.GetEnvironmentVariable("OTA_SHOTS_DIR") ?? Sweep.ShotsRoot + "/ota-33-shots";
        System.IO.Directory.CreateDirectory(dir);
        dialog.CaptureRenderedFrame()!.Save(System.IO.Path.Combine(dir, "v33-radial-slice-actions.png"));
        dialog.Close();
    }
}
