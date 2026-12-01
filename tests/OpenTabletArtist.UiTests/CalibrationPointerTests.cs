using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V32 (Digital Groceries' test of build 5, 1 Dec 2026, reproducing Daniel's GitHub #126 report): after the last point the
/// calibration screen says "Move the pen. If the cursor tracks the nib, Apply" but kept the pointer hidden. The overlay now
/// hides it only while capturing on a pen display (CalibrationOverlayWindow.UpdatePointer); here the page side.</summary>
public class CalibrationPointerTests
{
    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void The_page_says_an_intuos_needs_no_calibration()
    {
        Assert.Contains("pen displays", TabletDetailViewModel.CalibrationNotNeededText);
        Assert.Contains("doesn't need calibrating", TabletDetailViewModel.CalibrationNotNeededText);
        var vm = new TabletDetailViewModel();   // "Design Tablet": unknown kind, keeps the pen-display page
        Assert.False(vm.CalibrationNotNeeded);
        Assert.Contains("With the Design Tablet the pointer", vm.CalibrationNotNeededNote);   // names the tablet
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void The_note_is_in_the_attention_yellow()
    {
        var xaml = System.IO.File.ReadAllText(System.IO.Path.Combine(Root(), "OpenTabletArtist", "Views", "TabletDetailView.axaml"));
        var at = xaml.IndexOf("x:Name=\"CalibrationNotNeededNote\"", System.StringComparison.Ordinal);
        Assert.True(at > 0);
        var tag = xaml.Substring(at, xaml.IndexOf("/>", at, System.StringComparison.Ordinal) - at);
        Assert.Contains("AttentionTextBrush", tag);
    }

    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string f = "") =>
        System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(f)!, "..", ".."));
}
