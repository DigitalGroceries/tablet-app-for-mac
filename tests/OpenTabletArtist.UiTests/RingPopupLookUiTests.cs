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

namespace OpenTabletArtist.UiTests;

/// <summary>V36 item 82: Size and Transparency under "Show Touch Ring setting" live inside the wheel DataTemplate,
/// so they must bind to the TabletDetailViewModel ancestor rather than WheelSectionViewModel.</summary>
public class RingPopupLookUiTests
{
    [AvaloniaFact]
    public async Task Touch_ring_popup_size_and_transparency_controls_show_labels_and_values()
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
                var transpSlider = view.GetVisualDescendants().OfType<Slider>().First(c => c.Name == "RingPopupTransparencySlider");
                var transpBox = view.GetVisualDescendants().OfType<TextBox>().First(c => c.Name == "RingPopupTransparencyBox");

                Assert.True(sizeLabel.IsEffectivelyVisible);
                Assert.Equal("Size", sizeLabel.Text);
                Assert.True(sizeBox.IsEffectivelyVisible);
                Assert.Equal(3, sizeBox.ItemCount);
                Assert.Equal("Large", sizeBox.SelectedItem?.ToString());
                Assert.True(transpLabel.IsEffectivelyVisible);
                Assert.Equal("Transparency", transpLabel.Text);
                Assert.Equal(55, transpSlider.Value);
                Assert.Equal("55", transpBox.Text);

                var shotPath = Environment.GetEnvironmentVariable("OTA_RING_SHOT");
                if (!string.IsNullOrEmpty(shotPath))
                {
                    Dispatcher.UIThread.RunJobs();
                    w.UpdateLayout();
                    w.CaptureRenderedFrame()?.Save(shotPath);
                }

                sizeBox.SelectedIndex = 0;
                transpSlider.Value = 25;
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(0, RingPopupLook.Size);
                Assert.Equal("Small", sizeBox.SelectedItem?.ToString());
                Assert.Equal(25, RingPopupLook.Transparency);
                Assert.Equal("25", transpBox.Text);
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
