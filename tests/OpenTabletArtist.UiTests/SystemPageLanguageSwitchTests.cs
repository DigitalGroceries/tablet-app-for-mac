using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Newtonsoft.Json.Linq;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V35 #357 (test build 2, Digital Groceries 17 Dec 2026, screenshot 16.46.49: Bulgarian -> English with the Language box,
/// and from "Радиално меню" down the System page stayed Bulgarian): every text on Settings › System follows a language change at
/// once - the Radial menu section, the Settings backup card and the Diagnostic file card included.</summary>
[Collection(nameof(LanguageSwitchCollection))]
public class SystemPageLanguageSwitchTests
{
    sealed class NoDebug : OtdInterop.IDaemonDebugSession
    {
        public event Action<JObject>? DeviceReport { add { } remove { } }
        public System.Threading.Tasks.Task SetTabletDebugAsync(bool enabled) => System.Threading.Tasks.Task.CompletedTask;
    }

    private static readonly string[] Keys =
    {
        "radial.title", "radial.toggle", "backup.section", "backup.export", "backup.import", "backup.auto.title",
        "diag.zip.title", "diag.zip.button",
    };

    private static void Settle(Window w) { for (int i = 0; i < 6; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }

    private static HashSet<string> Shown(Window w) =>
        w.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToHashSet();

    [AvaloniaFact]
    public void Switching_language_redraws_the_whole_System_page()
    {
        Localizer.SetPreference("bg");
        var startup = new StartupViewModel { Backup = new BackupViewModel() };
        using var diag = new DiagnosticsViewModel(new NoDebug());
        var panel = new StackPanel();
        panel.Children.Add(new StartupView { DataContext = startup });
        panel.Children.Add(new DiagnosticFileView { DataContext = diag });
        var w = new Window { Content = new ScrollViewer { Content = panel }, Width = 1000, Height = 3000 };
        try
        {
            w.Show(); Settle(w);
            Localizer.SetPreference("en"); Settle(w);
            var en = Shown(w);
            foreach (var k in Keys)
            {
                var text = Localizer.T(k);
                Assert.True(en.Contains(text), $"English '{text}' ({k}) is not on the page after switching to English");
            }
            Localizer.SetPreference("bg"); Settle(w);
            var bg = Shown(w);
            foreach (var k in Keys)
            {
                Localizer.SetPreference("en"); var english = Localizer.T(k); Localizer.SetPreference("bg");
                Assert.False(bg.Contains(english), $"'{english}' ({k}) stayed English after switching to Bulgarian");
            }
            Settle(w);
        }
        finally { Localizer.SetPreference("en"); w.Close(); }
    }
}
