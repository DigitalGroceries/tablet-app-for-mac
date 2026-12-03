using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OtdInterop;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 #305, build 10 (Digital Groceries 3 Dec 2026: "The popup radial menu dosnt have the new app settings only the one on the pen page
/// has them but they dont talk to each other"): in an application with its own slices, the driver gets the menu as that application has it.</summary>
[Collection("AppSettings")]
public class RadialPerAppRuntimeTests
{
    sealed class Coordinator : ISettingsCoordinator
    {
        public Settings? CurrentSettings { get; set; }
        public Settings? Applied { get; private set; }
        public Task<SettingsApplyOutcome> ApplySettingsAsync(Settings settings) { Applied = settings; return Task.FromResult(SettingsApplyOutcome.Live); }
        public Task<SettingsRestoreOutcome> RestoreDefaultAsync() => Task.FromResult(SettingsRestoreOutcome.Restored);
        public Task<SettingsRestoreOutcome> RestoreFactoryAsync() => Task.FromResult(SettingsRestoreOutcome.Restored);
    }

    [AvaloniaFact]
    public async Task In_Logic_the_driver_gets_Logics_own_slices()
    {
        var tablet = "TestTablet-RadialPerApp-" + Guid.NewGuid().ToString("N")[..8];
        var logic = AppActions.For("com.apple.logic10")!;
        var key = logic.BundleIds.First();
        var menu = RadialMenuDefaults.Create(Localizer.Te);
        menu.Slices[0].PerApp = new Dictionary<string, RadialSlice>(StringComparer.Ordinal)
        {
            [key] = new RadialSlice { Label = "Play / Stop", Action = "Keys", Keys = "Space" },
        };
        var json = RadialMenuJson.Serialize(menu);
        var bindings = new BindingSettings();
        while (bindings.PenButtons.Count < 2) bindings.PenButtons.Add(null);
        bindings.PenButtons[1] = RadialMenuBinding.Make(json);
        try
        {
            PerAppBindingStore.Add(tablet, "com.apple.logic10", "Logic Pro", "/Applications/Logic Pro.app", bindings);
            PerAppBindingRuntime.SyncAllBindings(tablet, bindings);
            RadialMenuShare.ShareToStores(tablet, json);
            var settings = new Settings();
            settings.Profiles.Add(new Profile { Tablet = tablet, OutputMode = new OpenTabletDriver.Desktop.Reflection.PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)), BindingSettings = PerAppBindingStore.CloneBindings(bindings) });
            var coordinator = new Coordinator { CurrentSettings = settings };
            var runtime = new PerAppBindingRuntime(coordinator, () => tablet, () => false);

            await runtime.ApplyTargetAsync("com.apple.logic10", null);

            var sent = coordinator.Applied!.Profiles.Single(p => p.Tablet == tablet).BindingSettings.PenButtons[1];
            var shown = RadialMenuBinding.ReadMenu(sent);
            Assert.Equal("Play / Stop", shown.Slices[0].Label);
        }
        finally
        {
            PerAppBindingStore.Remove(tablet, "com.apple.logic10");
            foreach (var k in new[] { PerAppBindingRuntime.AllBindingsKey(tablet), RadialMenuShare.Key(tablet) }) AppSettings.Remove(k);
        }
    }
}
