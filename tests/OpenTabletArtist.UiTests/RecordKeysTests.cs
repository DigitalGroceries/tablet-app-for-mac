using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Helpers;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V36 item 31 (Digital Groceries 21 Dec 2026: "The user should be able to use their keyboard to setup a keyboard commands";
/// Record button chosen, "Use this design", 1 px lit red edge "Much better"): Record keys on the Keyboard tab of the Change… window
/// takes the combination pressed on the real keyboard, shown on the on-screen keys, then stops.</summary>
[Collection("InWindowSheet")]   // V36 44d: sheet tests share InWindowSheet's state and the one UI thread; run them one at a time
public class RecordKeysTests
{
    private static void Settle(Window w) { for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }

    private static void Open(Action<MainWindow, BindingEditorViewModel, BindingEditorDialog> body)
    {
        var mw = new MainWindow { Width = 1100, Height = 1000 };
        mw.Show();
        InWindowSheet.MainOverride = () => mw;
        BindingEditorDialog? dialog = null;
        try
        {
            var vm = new BindingEditorViewModel(AuxBinding.Unbound, "Pen button 1");
            using (BindingEditorContext.KeyboardSettingsScope(() => { }))
            {
                dialog = new BindingEditorDialog(vm);
                _ = InWindowSheet.ShowDialogAsync(dialog, mw);
            }
            Settle(mw);
            body(mw, vm, dialog);
        }
        finally { dialog?.Close(); Settle(mw); InWindowSheet.MainOverride = null; mw.Close(); }
    }

    private static Button RecordButton(Window mw) => mw.GetVisualDescendants().OfType<Button>().First(b => b.Name == "RecordKeysButton");

    private static void StartRecording(MainWindow mw, BindingEditorViewModel vm)
    {
        var b = RecordButton(mw);
        b.Command!.Execute(null);
        b.Focus();                    // as after a click: Space or Return on the focused button must not stop it
        Settle(mw);
        Assert.True(vm.IsRecordingKeys);
    }

    [AvaloniaFact]
    public void Recording_shows_Stop_and_the_hint_then_takes_a_combination_from_the_keyboard()
    {
        Open((mw, vm, _) =>
        {
            Assert.Equal("Record keys", vm.RecordKeysLabel);
            StartRecording(mw, vm);
            Assert.Equal("Stop recording", vm.RecordKeysLabel);
            var status = mw.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "RecordKeysStatus");
            Assert.True(status.IsEffectivelyVisible);
            Assert.Equal("Press the keys on your keyboard…", status.Text);

            mw.KeyPress(Key.A, RawInputModifiers.Shift | RawInputModifiers.Meta, PhysicalKey.A, "a");
            Settle(mw);
            Assert.False(vm.IsRecordingKeys);
            Assert.Equal("A", vm.SelectedKeyOption?.Value);
            Assert.True(vm.Shift); Assert.True(vm.Cmd); Assert.False(vm.Ctrl); Assert.False(vm.Alt);
            Assert.Equal("Record keys", vm.RecordKeysLabel);
            Assert.False(status.IsEffectivelyVisible);
        });
    }

    /// <summary>Digital Groceries 22 Dec 2026: "The red dot on the recording key has to have 2 colours - dark red for not recording and
    /// bright red for recording". Brightness = the dot's middle colour, R+G+B.</summary>
    internal static int DotBrightness(Avalonia.Controls.Shapes.Ellipse dot)
    {
        var stops = ((Avalonia.Media.IGradientBrush)dot.Fill!).GradientStops.Select(st => st.Color).ToArray();
        var c = stops[stops.Length / 2];
        Assert.True(c.R > c.G + 40 && c.R > c.B + 40, $"dot is not red: {c}");
        return c.R + c.G + c.B;
    }

    [AvaloniaFact]
    public void The_dot_is_dark_red_until_recording_then_bright_red()
    {
        Open((mw, vm, _) =>
        {
            var dot = mw.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().First(e => e.Name == "RecordKeysDot");
            int idle = DotBrightness(dot);
            StartRecording(mw, vm);
            int on = DotBrightness(dot);
            Assert.True(on > idle + 120, $"recording dot {on} not clearly brighter than idle {idle}");
            mw.KeyPress(Key.B, RawInputModifiers.None, PhysicalKey.B, "b");
            Settle(mw);
            Assert.Equal(idle, DotBrightness(dot));
        });
    }

    [AvaloniaFact]
    public void Escape_Return_and_Space_are_recorded_as_keys_and_do_not_close_the_window()
    {
        Open((mw, vm, dialog) =>
        {
            foreach (var (key, phys, name) in new[] { (Key.Escape, PhysicalKey.Escape, "Escape"), (Key.Enter, PhysicalKey.Enter, "Enter"), (Key.Space, PhysicalKey.Space, "Space") })
            {
                StartRecording(mw, vm);
                mw.KeyPress(key, RawInputModifiers.None, phys, null);
                Settle(mw);
                Assert.False(vm.IsRecordingKeys);
                Assert.Equal(name, vm.SelectedKeyOption?.Value);
                Assert.True(dialog.IsVisible || mw.GetVisualDescendants().Any(b => b.Name == "RecordKeysButton"), $"{name} closed the window");
            }
        });
    }

    [AvaloniaFact]
    public void Keys_are_recorded_by_their_place_not_by_the_letter_typed()
    {
        Open((mw, vm, _) =>
        {
            // French keyboard: the key at the Q place types "a"; Bulgarian: the key at the A place types "а" (Cyrillic).
            StartRecording(mw, vm);
            mw.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.Q, "a");
            Settle(mw);
            Assert.Equal("Q", vm.SelectedKeyOption?.Value);
            StartRecording(mw, vm);
            mw.KeyPress(Key.None, RawInputModifiers.Meta, PhysicalKey.A, "а");
            Settle(mw);
            Assert.Equal("A", vm.SelectedKeyOption?.Value);
            Assert.True(vm.Cmd);
        });
    }

    [AvaloniaFact]
    public void A_modifier_let_go_on_its_own_is_recorded_alone()
    {
        Open((mw, vm, _) =>
        {
            vm.PickKeyCommand.Execute(null);
            StartRecording(mw, vm);
            mw.KeyPress(Key.LeftShift, RawInputModifiers.Shift, PhysicalKey.ShiftLeft, null);
            Settle(mw);
            Assert.True(vm.IsRecordingKeys);          // still waiting: Shift could start Shift+key
            mw.KeyRelease(Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, null);
            Settle(mw);
            Assert.False(vm.IsRecordingKeys);
            Assert.True(vm.Shift);
            Assert.Null(vm.SelectedKeyOption);
            Assert.True(vm.CanSave);
        });
    }

    [AvaloniaFact]
    public void Stop_recording_changes_nothing_and_Escape_cancels_again_when_not_recording()
    {
        Open((mw, vm, _) =>
        {
            StartRecording(mw, vm);
            RecordButton(mw).Command!.Execute(null);
            Settle(mw);
            Assert.False(vm.IsRecordingKeys);
            Assert.Null(vm.SelectedKeyOption);
            Assert.False(vm.Shift || vm.Ctrl || vm.Alt || vm.Cmd);

            bool closed = false;
            vm.CloseRequested += () => closed = true;
            mw.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Settle(mw);
            Assert.True(closed, "Escape no longer cancels when not recording");
        });
    }

    [AvaloniaFact]
    public void Leaving_the_Keyboard_tab_stops_recording()
    {
        Open((mw, vm, _) =>
        {
            StartRecording(mw, vm);
            vm.IsMouseTab = true;
            Settle(mw);
            Assert.False(vm.IsRecordingKeys);
        });
    }

    [AvaloniaFact]
    public void The_Record_keys_button_uses_the_shared_red_edge_style()
    {
        Open((mw, _, _) => AssertRecordButton(RecordButton(mw)));
    }

    /// <summary>Both Record buttons use Button.recordButton (Themes/Styles.axaml), whose drawn 1 px red edge, lit from the top left,
    /// is checked on the real pixels in every look by SweepTests.RecordButtonEdgeTests.</summary>
    internal static void AssertRecordButton(Button b)
    {
        Assert.Contains("recordButton", b.Classes);
        var cp = b.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
        Assert.Equal(1, cp.BorderThickness.Top);
        // The drawn edge is the red one, not the raised button's grey edge that used to cover it.
        var reds = cp.BorderBrush switch
        {
            Avalonia.Media.ISolidColorBrush sb => new[] { sb.Color },
            Avalonia.Media.IGradientBrush gb => gb.GradientStops.Select(st => st.Color).ToArray(),
            _ => Array.Empty<Avalonia.Media.Color>(),
        };
        Assert.True(reds.Length > 0 && reds.All(c => c.R > c.G + 40 && c.R > c.B + 40), $"{b.Name}: edge brush is not red: {cp.BorderBrush}");
    }
}
