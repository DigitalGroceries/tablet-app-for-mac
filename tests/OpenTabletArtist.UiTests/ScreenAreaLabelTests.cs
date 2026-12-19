using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OtdInterop;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>Version 35, 3a7 test finding A12 (Digital Groceries, 19 Dec 2026: "SCREEN AREA font isnt big enough to reach the end of
/// the One Display and All Displays"): the label spans from the switch's left edge to the words' right edge, as in the mockup.</summary>
public class ScreenAreaLabelTests
{
    private sealed class FixedDisplays(IReadOnlyList<DisplayInfo> displays) : IDisplayEnumerator
    {
        public IReadOnlyList<DisplayInfo> Enumerate() => displays;
    }

    [AvaloniaFact]
    public void The_label_runs_from_the_switch_to_the_end_of_the_words()
    {
        DisplayEnumerator.Use(new FixedDisplays(new DisplayInfo[]
        {
            new(1, "Laptop", 1496, 967, 0, 0, true),
            new(2, "TV", 3360, 1890, 1496, 0, false),
        }));
        try
        {
            var settings = new Settings { Profiles = new ProfileCollection { new Profile
            {
                OutputMode = new OpenTabletDriver.Desktop.Reflection.PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)),
                Tablet = "Screen Area Label Tablet",
                AbsoluteModeSettings = new AbsoluteModeSettings
                {
                    Display = new AreaSettings { Width = 1496, Height = 967, X = 748, Y = 483.5f },
                    Tablet = new AreaSettings { Width = 200, Height = 125, X = 100, Y = 62.5f },
                },
            } } };
            var vm = new TabletDetailViewModel(settings.Profiles.First(), settings,
                applyAction: _ => Task.FromResult(SettingsApplyOutcome.Live),
                refreshAction: () => Task.FromResult<(Settings?, Profile?)>((settings, settings.Profiles.First())),
                tabletDigitizer: (269f, 168f));
            vm.RequestTab(TabletDetailTab.DisplayMapping);
            var view = new TabletDetailView { DataContext = vm };
            var window = new Window { Content = view, Width = 1200, Height = 1000 };
            window.Show();
            vm.RefreshDisplaysCommand.Execute(null);
            for (int i = 0; i < 4; i++)
            {
                window.Measure(new Size(1200, 1000));
                window.Arrange(new Rect(0, 0, 1200, 1000));
                Dispatcher.UIThread.RunJobs();
            }

            var label = view.FindControl<TextBlock>("LblScreenArea")!;
            var sw = view.FindControl<Avalonia.Controls.Primitives.ToggleButton>("AllDisplaysSwitch")!;
            var words = view.FindControl<Grid>("ScreenAreaWords")!;
            Assert.True(label.IsEffectivelyVisible, "the SCREEN AREA block shows with two screens");

            var labelLeft = label.TranslatePoint(new Point(0, 0), view)!.Value.X;
            var switchLeft = sw.TranslatePoint(new Point(0, 0), view)!.Value.X;
            var wordsRight = words.TranslatePoint(new Point(0, 0), view)!.Value.X + words.DesiredSize.Width;
            var text = label.TextLayout.WidthIncludingTrailingWhitespace;

            Assert.Equal(switchLeft, labelLeft, 1.0);
            Assert.InRange(labelLeft + text, wordsRight - 2.5, wordsRight + 0.5);
            Assert.True(label.FontSize > 15, $"font {label.FontSize}: bigger than the words' 15");
            window.Close();
        }
        finally { DisplayEnumerator.Use(null); }
    }
}
