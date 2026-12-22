using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>Version 31 test build 3 (the owner's screenshot of 1 Dec 2026, "all smashed together"): with "Move pen to
/// scroll" chosen, Speed lay under Clear / Save / Cancel and the Reverse switch was cut off below them. Everything on
/// the Scroll tab must lie above the buttons, and without having to scroll.</summary>
[Collection("InWindowSheet")]   // V36 44d: sheet tests share InWindowSheet's state and the one UI thread; run them one at a time
public class ScrollTabFitsTests
{
    [AvaloniaFact]
    public void Speed_and_the_Reverse_switch_lie_above_the_buttons()
    {
        var vm = new BindingEditorViewModel(AuxBinding.Unbound, "Pen button 2");
        var dialog = new BindingEditorDialog(vm);
        dialog.Show();
        vm.SelectedTabIndex = BindingEditorViewModel.ScrollTab;
        vm.SelectedScroll = PenScrollBinding.ScrollValue;
        for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); dialog.UpdateLayout(); }

        Assert.True(vm.ShowGestureInvert);
        var scroller = dialog.FindControl<ScrollViewer>("ScrollTabScroller")!;
        var reverse = dialog.FindControl<Grid>("ReverseRow")!;
        Assert.True(reverse.IsEffectivelyVisible);
        Assert.True(scroller.Extent.Height <= scroller.Viewport.Height + 0.5,
            $"the Scroll tab needs {scroller.Extent.Height:0} pt and has {scroller.Viewport.Height:0}");
        double Bottom(Visual v) => v.TranslatePoint(new Point(0, v.Bounds.Height), dialog)!.Value.Y;
        double Top(Visual v) => v.TranslatePoint(new Point(0, 0), dialog)!.Value.Y;
        var save = dialog.GetVisualDescendants().OfType<Button>().First(b => b.IsDefault || (b.Content as string) == "Save");
        Assert.True(Bottom(reverse) < Top(save), $"the Reverse switch ends at {Bottom(reverse):0}, Save starts at {Top(save):0}");
        dialog.Close();
    }
}
