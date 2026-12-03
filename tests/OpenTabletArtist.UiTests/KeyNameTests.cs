using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using OtdInterop;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 #286: each ExpressKey's own name ("Play / Stop"), through the real editor, kept per application.</summary>
public class KeyNameTests
{
    private const string Logic = "com.apple.logic10";
    private static string NewTablet() => "TestTablet-KeyName-" + Guid.NewGuid().ToString("N")[..8];

    private static Settings SettingsFor(string tablet)
    {
        var profile = new Profile
        {
            OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)),
            Tablet = tablet,
        };
        profile.BindingSettings.AuxButtons = new PluginSettingStoreCollection();
        foreach (var k in new[] { "Space", "R", "Enter" }) profile.BindingSettings.AuxButtons.Add(AuxKeyBinding.MakeKeyBinding(k)!);
        return new Settings { Profiles = new ProfileCollection { profile } };
    }

    private static TabletDetailViewModel Editor(Settings s) =>
        new(s.Profiles[0], s, applyAction: _ => Task.FromResult(SettingsApplyOutcome.Live));

    private static async Task Name(TabletDetailViewModel vm, int key, string name)
    {
        var card = vm.AuxButtons[key - 1];
        Assert.True(card.ShowNameItem);
        card.StartNamingCommand.Execute(null);
        card.NameDraft = name;
        await card.SaveNameCommand.ExecuteAsync(null);
        for (int i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(10, TestContext.Current.CancellationToken); }
    }

    [AvaloniaFact]
    public async Task ANameIsKeptForItsApplication_AndComesBackInAFreshEditor()
    {
        var tablet = NewTablet(); var s = SettingsFor(tablet);
        PerAppBindingStore.Add(tablet, Logic, "Logic Pro", "", s.Profiles[0].BindingSettings);
        var vm = Editor(s);
        vm.SelectedAppBundleId = Logic;
        await Name(vm, 1, "Play / Stop");
        Assert.Equal("Play / Stop", vm.AuxButtons[0].Label);
        Assert.StartsWith("Button 1 · ", vm.AuxButtons[0].SummaryLine);

        vm.SelectedAppBundleId = null;                     // All has no names
        Assert.Equal("Button 1", vm.AuxButtons[0].Label);

        var again = Editor(s);
        again.SelectedAppBundleId = Logic;
        Assert.Equal("Play / Stop", again.AuxButtons[0].Label);
        Assert.Equal("Button 2", again.AuxButtons[1].Label);

        // naming never touches what the driver gets
        Assert.Equal(new[] { "Space", "R", "Enter" },
            PerAppBindingStore.Find(tablet, Logic)!.Bindings.AuxButtons.Select(AuxKeyBinding.ReadKey).ToArray());
    }

    [AvaloniaFact]
    public async Task ANewApplication_StartsWithAllsNames()
    {
        var tablet = NewTablet(); var s = SettingsFor(tablet); var vm = Editor(s);
        await Name(vm, 3, "Go to Beginning");
        await vm.AddApplicationAsync(new MacAppCandidate(Logic, "Logic Pro", ""));
        Assert.Equal(Logic, vm.SelectedAppBundleId);
        Assert.Equal("Go to Beginning", vm.AuxButtons[2].Label);
    }
}
