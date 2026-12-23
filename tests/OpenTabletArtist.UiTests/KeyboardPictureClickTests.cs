using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OtdInterop;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V36 item 18 (Digital Groceries 21 Dec 2026: "The keyboard should be clickable opening the floating keyboard when clicked."): a click on
/// the keyboard picture of Tablet &gt; Keyboard opens the real floating keyboard; a second click closes it.</summary>
public class KeyboardPictureClickTests
{
    [AvaloniaFact]
    public void Clicking_the_keyboard_picture_opens_and_closes_the_floating_keyboard()
    {
        _ = new ThemeViewModel();
        var dir = Path.Combine(Path.GetTempPath(), "ota-kbpic-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        FloatingKeyboard.OpenFlagPath = Path.Combine(dir, "keyboard-open");
        FloatingKeyboard.CommandFilePath = Path.Combine(dir, "keyboard-cmd");
        AppSettings.Set(FloatingKeyboard.PositionKey, "");
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
        var settings = new Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, applyAction: s => Task.FromResult(SettingsApplyOutcome.Live),
            refreshAction: () => Task.FromResult<(Settings?, Profile?)>((settings, profile)));
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 1000 }; w.Show();
        void S() { for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }
        try
        {
            view.FindControl<RadioButton>("KeyboardTab")!.IsChecked = true; S();
            var pic = view.FindControl<Control>("FloatingKeyboardPicture")!;
            Assert.True(pic.IsEffectivelyVisible);
            Assert.True(pic.IsHitTestVisible);
            pic.BringIntoView(); S();
            var centre = pic.TranslatePoint(new Point(pic.Bounds.Width / 2, pic.Bounds.Height / 2), w)!.Value;
            w.MouseDown(centre, MouseButton.Left); w.MouseUp(centre, MouseButton.Left); S();
            Assert.True(FloatingKeyboard.Current?.IsShown == true, "the first click did not open the floating keyboard");
            w.MouseDown(centre, MouseButton.Left); w.MouseUp(centre, MouseButton.Left); S();
            Assert.False(FloatingKeyboard.Current!.IsShown, "the second click did not close it");
        }
        finally
        {
            FloatingKeyboard.Current?.Dispose();
            w.Close(); vm.Dispose();
            FloatingKeyboard.OpenFlagPath = FloatingKeyboardFiles.OpenFlag;
            FloatingKeyboard.CommandFilePath = FloatingKeyboardFiles.CommandFile;
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }
}
