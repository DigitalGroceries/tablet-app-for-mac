using Avalonia.Headless.XUnit;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>Digital Groceries 17 Dec 2026 ("Check the whole app for any windows OS style Stop and replace it with macOS Play/Pause"; "No
/// duplicates"): the Media tab has no Stop; an older Stop binding opens and reads as Play / Pause (the driver sends Play/Pause for it).</summary>
[Collection("InWindowSheet")]   // V36 44d: sheet tests share InWindowSheet's state and the one UI thread; run them one at a time
public class NoStopOnTheMacTests
{
    [AvaloniaFact]
    public void An_older_Stop_binding_opens_as_Play_Pause()
    {
        var stop = new AuxBinding(AuxKind.Keyboard, new AuxCombo(false, false, false, "StopSong"), AuxKeyBinding.None, AuxKeyBinding.None);
        var vm = new BindingEditorViewModel(stop, "Pen button 1");
        Assert.True(vm.IsMediaTab);
        Assert.Equal("PlayPause", vm.SelectedMediaKey);
        Assert.Equal("Play / Pause", AuxKeyBinding.Describe(stop));
    }

    [Fact]
    public void The_Media_tab_has_no_Stop_button()
    {
        var xaml = System.IO.File.ReadAllText(System.IO.Path.Combine(RepoRoot(), "OpenTabletArtist/Views/BindingEditorDialog.axaml"));
        Assert.DoesNotContain("ConverterParameter=StopSong", xaml);
    }

    private static string RepoRoot()
    {
        var d = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !System.IO.File.Exists(System.IO.Path.Combine(d.FullName, "OpenTabletArtist.slnx"))) d = d.Parent;
        return d!.FullName;
    }
}
