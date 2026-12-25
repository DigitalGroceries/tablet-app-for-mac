using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using OtdInterop;
using Xunit;

namespace OpenTabletArtist.SweepTests;

public class RingPopupLookShots
{
    [AvaloniaFact]
    public async Task Touch_ring_popup_size_and_transparency_row_renders_cleanly()
    {
        var savedSize = RingPopupLook.Size;
        var savedTransp = RingPopupLook.Transparency;
        RingPopupLook.Size = 2;
        RingPopupLook.Transparency = RingPopupLook.DefaultTransparency;
        try
        {
            _ = new ThemeViewModel();
            var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) };
            var ring = new WheelBindingSettings
            {
                ClockwiseRotation = AuxKeyBinding.MakeBinding(new AuxCombo(false, false, false, "Equal", true)),
                CounterClockwiseRotation = AuxKeyBinding.MakeBinding(new AuxCombo(false, false, false, "Minus", true)),
                WheelButtons = new PluginSettingStoreCollection(new[] { AuxKeyBinding.MakeBinding(new AuxCombo(false, false, false, "D1", false))! }),
                ClockwiseActivationThreshold = 5, CounterClockwiseActivationThreshold = 5,
            };
            profile.BindingSettings.WheelBindings = new List<WheelBindingSettings> { ring };
            var settings = new Settings { Profiles = new ProfileCollection { profile } };
            var vm = new TabletDetailViewModel(profile, settings,
                applyAction: _ => Task.FromResult(SettingsApplyOutcome.Live),
                refreshAction: () => Task.FromResult<(Settings?, Profile?)>((settings, profile)));
            var view = new TabletDetailView { DataContext = vm };
            var w = new Window { Content = view, Width = 1100, Height = 920 };
            w.Show();
            try
            {
                view.FindControl<RadioButton>("WheelsTab")!.IsChecked = true;
                for (int i = 0; i < 40 && !(vm.Wheels.Count > 0 && vm.Wheels[0].RingModes?.IsOn == true); i++)
                {
                    Dispatcher.UIThread.RunJobs();
                    await Task.Delay(25, TestContext.Current.CancellationToken);
                }
                for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }

                var sizeLabel = view.GetVisualDescendants().OfType<TextBlock>().First(c => c.Name == "LblRingPopupSize");
                var sizeBox = view.GetVisualDescendants().OfType<ComboBox>().First(c => c.Name == "RingPopupSizeBox");
                var transpLabel = view.GetVisualDescendants().OfType<TextBlock>().First(c => c.Name == "LblRingPopupTransparency");
                var transpBox = view.GetVisualDescendants().OfType<TextBox>().First(c => c.Name == "RingPopupTransparencyBox");
                Assert.Equal("Size", sizeLabel.Text);
                Assert.Equal("Large", sizeBox.SelectedItem?.ToString());
                Assert.Equal("Transparency", transpLabel.Text);
                Assert.Equal("55", transpBox.Text);

                var shotPath = Environment.GetEnvironmentVariable("OTA_RING_SHOT");
                if (!string.IsNullOrEmpty(shotPath))
                {
                    w.CaptureRenderedFrame()!.Save(shotPath);
                }
            }
            finally { w.Close(); vm.Dispose(); }
        }
        finally
        {
            RingPopupLook.Size = savedSize;
            RingPopupLook.Transparency = savedTransp;
        }
    }
}
