using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;
using OtdInterop;
using OtdInterop.Tests;
using OpenTabletArtist.Tests;

namespace OpenTabletArtist.UiTests;

/// <summary>V36 item 48 M2 (the owner's test 23 Dec 2026): on the Mapping tab the arrow keys move the chosen patch 1 px, Shift + arrow 10 px;
/// a held run is one Undo step.</summary>
public class PatchArrowKeysTests
{
    [AvaloniaFact]
    public void Arrow_keys_move_the_chosen_patch_and_a_run_is_one_undo_step()
    {
        _ = new ThemeViewModel();
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) }; TestPens.Arm(profile);
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings);
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 900 }; w.Show();
        var oldEdited = ScreenMasks.Edited;
        int undoSteps = 0;
        ScreenMasks.Edited = _ => undoSteps++;
        try
        {
            view.FindControl<RadioButton>("MappingTab")!.IsChecked = true; Dispatcher.UIThread.RunJobs();
            vm.PatchFrame = new Avalonia.Rect(0, 0, 1728, 1117);
            ScreenMasks.SetRaw("");
            ScreenMasks.Save(new[] { new ScreenMasks.Mask(100, 200, 50, 40) });
            ScreenMasks.Chosen = 0; Dispatcher.UIThread.RunJobs();
            var diagram = view.FindControl<Control>("ActiveAreaDiagramControl")!;
            Assert.True(vm.HasChosenPatch, "a patch is chosen");
            Assert.True(diagram.Focusable, "the drawing can take the keyboard after a patch is chosen");
            // the headless window has no tablet area, so the drawing isn't shown: send the keys as if it had the keyboard
            void Key(Avalonia.Input.Key k, KeyModifiers mods, Control source)
            {
                view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = k, KeyModifiers = mods, Source = source });
                view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = k, KeyModifiers = mods, Source = source });
                Dispatcher.UIThread.RunJobs();
            }

            Key(Avalonia.Input.Key.Right, KeyModifiers.None, diagram);
            Assert.Equal(101, ScreenMasks.Load()[0].X);
            Assert.Equal(1, undoSteps);

            Key(Avalonia.Input.Key.Down, KeyModifiers.Shift, diagram);
            Assert.Equal(210, ScreenMasks.Load()[0].Y);
            Assert.Equal(2, undoSteps);

            // a held key: macOS repeats the key-down (the headless keyboard sends one), so the repeats go straight to the view model;
            // the whole run is one Undo step, taken when the key is let go
            Assert.True(vm.NudgeChosenPatch(1, 0)); Assert.True(vm.NudgeChosenPatch(1, 0)); Assert.True(vm.NudgeChosenPatch(1, 0));
            vm.EndPatchNudge();
            Assert.Equal(104, ScreenMasks.Load()[0].X);
            Assert.Equal(3, undoSteps);

        }
        finally
        {
            ScreenMasks.Edited = oldEdited;
            ScreenMasks.SetRaw(""); ScreenMasks.Chosen = -1;
            w.Close();
        }
    }
}
