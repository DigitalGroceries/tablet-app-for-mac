using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Newtonsoft.Json.Linq;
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

/// <summary>V36 item 48 T4 (the owner's test 23 Dec 2026: "The pen graphic does not move when the pen moves"; the app stopped the live
/// pen stream whenever the Pen tab was left, so the Tilt &amp; rotation picture froze on its last reading): the stream runs while a tab that
/// shows live pen or finger data is open, and stops on the others.</summary>
public class LiveFeedTabsTests
{
    private sealed class FakeFeed : IDaemonDebugSession
    {
        public event Action<JObject>? DeviceReport { add { } remove { } }
        public bool Enabled;
        public Task SetTabletDebugAsync(bool enabled) { Enabled = enabled; return Task.CompletedTask; }
    }

    [AvaloniaTheory]
    [InlineData("TiltTab", true)]
    [InlineData("TouchTab", true)]
    [InlineData("PenTab", true)]
    [InlineData("MappingTab", false)]
    [InlineData("KeyboardTab", false)]
    public void The_live_pen_stream_runs_only_on_live_tabs(string tab, bool live)
    {
        _ = new ThemeViewModel();
        var feed = new FakeFeed();
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)) }; TestPens.Arm(profile);
        var settings = new OpenTabletDriver.Desktop.Settings { Profiles = new ProfileCollection { profile } };
        var vm = new TabletDetailViewModel(profile, settings, penInput: feed);
        var view = new TabletDetailView { DataContext = vm };
        var w = new Window { Content = view, Width = 1100, Height = 900 }; w.Show();
        // start from a tab that is not live, then open the tab under test
        view.FindControl<RadioButton>("MappingTab")!.IsChecked = true; Dispatcher.UIThread.RunJobs();
        view.FindControl<RadioButton>(tab)!.IsChecked = true; Dispatcher.UIThread.RunJobs();
        Assert.Equal(live, feed.Enabled);
        w.Close();
    }
}
