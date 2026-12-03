using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

using OpenTabletArtist.Helpers;

namespace OpenTabletArtist.Views;

/// <summary>R18: the in-app user manual. Renders Assets/manual/manual.md (the same source as the PDF) with a
/// small Markdown subset: #/##/### headings, paragraphs, "- " lists, tables, images and **bold**.
/// Opened by the '?' button and by Get help / User manual on Home.</summary>
public sealed class ManualWindow : Window
{
    private static ManualWindow? _open;
    private const string Root = "avares://OpenTabletArtist/Assets/manual/";

    public static void ShowManual()
    {
        // Item 28: the manual lives in the main window; activating its (never shown) window would open it on its own.
        if (_open != null) { AppMenu.Window?.BringToFront("manual already open"); return; }
        _open = new ManualWindow();
        _open.Closed += (_, _) => _open = null;
        OpenTabletArtist.Helpers.InWindowSheet.Show(_open);
    }

    public ManualWindow()
    {
        Title = "Tablet App for Mac – User Manual";
        Width = 860; Height = 900; MinWidth = 560;
        Title = Services.Localizer.Te("manual.title", "User manual");
        var page = Build(InApp(Load(Services.Localizer.ResolvedCode)), action =>
        {
            Close();   // the page or window the button opens is behind this sheet
            Avalonia.Threading.Dispatcher.UIThread.Post(() => DoFix(action));
        });
        if (Services.AppLinks.Manual is { } url)
        {
            var online = new Button { Content = Services.Localizer.Te("manual.open_online", "Open online version"), Classes = { "homeLink" },
                Padding = new Thickness(0), Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Left, FontSize = 12 };
            online.Fg("TextSecondaryBrush");
            online.Click += (_, _) => Services.PlatformShell.OpenUrl(url);
            page.Children.Insert(0, online);
        }
        Content = new ScrollViewer { Content = page, Padding = new Thickness(36, 28) };
    }

    internal static string Load() => Load("en");

    /// <summary>V33 (Digital Groceries 3 Dec 2026: "the in-app manual explains how the app needs to be installed which is like to find
    /// explanation on how to open a box inside the box"; plan agreed "y"): inside the app the manual starts with using the app. The
    /// install sections are left out here (the PDF and the website keep them first, for people who don't have the app yet), and one
    /// line under the version points to the online manual for installing on another Mac. "Something doesn't work?" stays.</summary>
    internal static readonly string[] InstallSections =
        { "Before you start", "Quick start", "Introduction and requirements", "Install and first launch" };

    internal static string InApp(string md)
    {
        var lines = md.Replace("\r\n", "\n").Split('\n');
        var kept = new List<string>();
        bool skip = false, noted = false;
        foreach (var line in lines)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
                skip = Array.IndexOf(InstallSections, line[3..].Trim()) >= 0;
            if (skip) continue;
            kept.Add(line);
            if (!noted && line.StartsWith("App version ", StringComparison.Ordinal))
            {
                kept.Add("");
                kept.Add(Services.Localizer.Te("manual.install_elsewhere",
                    "Installing the app on another Mac? The install steps are in the online version (the button above)."));
                noted = true;
            }
        }
        return string.Join("\n", kept);
    }

    /// <summary>The manual in <paramref name="lang"/> (manual.&lt;code&gt;.md) when there is one, else English.
    /// Everything is read from the app itself, so no internet connection is needed.</summary>
    internal static string Load(string? lang)
    {
        foreach (var name in ManualFileNames(lang))
        {
            try
            {
                var uri = new Uri(Root + name);
                if (!AssetLoader.Exists(uri)) continue;
                using var s = AssetLoader.Open(uri);
                return new StreamReader(s).ReadToEnd();
            }
            catch (Exception) { /* try the next */ }
        }
        return "# User manual";
    }

    /// <summary>Pure: the files tried, in order (unit-tested).</summary>
    internal static IEnumerable<string> ManualFileNames(string? lang)
    {
        if (!string.IsNullOrEmpty(lang) && lang != "en" && lang != "system") yield return $"manual.{lang}.md";
        yield return "manual.md";
    }

    // Theme keys, not fixed colours (Version 19 BETA 3): the manual follows the app's Light/Dark theme.
    private const string BodyKey = "TextSecondaryBrush", HeadKey = "TextPrimaryBrush", MutedKey = "TextMutedBrush";

    /// <summary>V30 #200 B5: what a "Something doesn't work?" button does (manual.md line <c>[Text](app:action)</c>).</summary>
    internal static void DoFix(string action)
    {
        Services.AppLog.Info($"Manual: help button '{action}'.");
        switch (action)
        {
            case "report": _ = ReportWindow.OpenAsync("manual"); break;
            case "pointer": Services.PlatformShell.OpenAccessibilitySettings(); break;
            default: Services.HelpFixes.Run?.Invoke(action); break;
        }
    }

    internal static StackPanel Build(string md, Action<string>? onFix = null)
    {
        var root = new StackPanel { Spacing = 8, MaxWidth = 780 };
        var para = new List<string>();
        void Flush()
        {
            if (para.Count == 0) return;
            root.Children.Add(Inline(string.Join(" ", para), 14));
            para.Clear();
        }
        foreach (var raw in md.Replace("\r", "").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0) { Flush(); continue; }
            // V30 #200 B5: a line that is only an app link is an in-app button (an unknown one is left out).
            if (System.Text.RegularExpressions.Regex.IsMatch(line.Trim(), @"^\[[^\]]+\]\(app:[^)]*\)$"))
            {
                Flush();
                if (Services.HelpFixes.ParseLine(line) is { } fix)
                {
                    var b = new Button { Name = "HelpFix_" + fix.Action, Content = fix.Text, Padding = new Thickness(16, 6),
                        HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6), Tag = fix.Action };
                    if (Application.Current?.TryFindResource("AccentButton", out var accent) == true && accent is Avalonia.Styling.ControlTheme theme)
                        b.Theme = theme;
                    b.Click += (_, _) => (onFix ?? DoFix)(fix.Action);
                    root.Children.Add(b);
                }
                continue;
            }
            if (line.StartsWith("#"))
            {
                Flush();
                int level = line.TakeWhile(c => c == '#').Count();
                root.Children.Add(new TextBlock {
                    Text = line[level..].Trim(), TextWrapping = TextWrapping.Wrap,
                    FontSize = level == 1 ? 26 : level == 2 ? 20 : 16, FontWeight = FontWeight.SemiBold,
                    Margin = new Thickness(0, level == 1 ? 4 : 14, 0, 2),
                }.Fg(HeadKey));
            }
            else if (line.StartsWith("- "))
            {
                Flush();
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("18,*") };
                g.Children.Add(new TextBlock { Text = "•" }.Fg(BodyKey));
                var t = Inline(line[2..], 14); Grid.SetColumn(t, 1); g.Children.Add(t);
                root.Children.Add(g);
            }
            else if (System.Text.RegularExpressions.Regex.Match(line, @"^(\d+)\. (.*)$") is { Success: true } num)
            {
                Flush();
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("24,*") };
                g.Children.Add(new TextBlock { Text = num.Groups[1].Value + ".", FontSize = 14 }.Fg(BodyKey));
                var t = Inline(num.Groups[2].Value, 14); Grid.SetColumn(t, 1); g.Children.Add(t);
                root.Children.Add(g);
            }
            else if (line.StartsWith("|"))
            {
                Flush();
                if (line.Replace("|", "").Replace("-", "").Replace(":", "").Trim().Length == 0) continue;
                var cells = line.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", cells.Select((_, i) => i == 0 ? "220" : "*"))) };
                for (int i = 0; i < cells.Length; i++)
                {
                    var t = Inline(cells[i], 13); t.Margin = new Thickness(0, 0, 12, 0); Grid.SetColumn(t, i); g.Children.Add(t);
                }
                root.Children.Add(g);
            }
            else if (line.StartsWith("!["))
            {
                Flush();
                var path = line[(line.IndexOf('(') + 1)..line.LastIndexOf(')')];
                try
                {
                    using var s = AssetLoader.Open(new Uri(Root + path));
                    root.Children.Add(new Image { Source = new Bitmap(s), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4) });
                }
                catch (Exception) { root.Children.Add(new TextBlock { Text = $"[{path}]" }.Fg(MutedKey)); }
            }
            else para.Add(line.Trim());
        }
        Flush();
        return root;
    }

    /// <summary>A paragraph with **bold** runs.</summary>
    private static TextBlock Inline(string s, double size)
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = size }.Fg(BodyKey);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\[([^\]]+)\]\(([^)]+)\)", "$1");
        var parts = s.Split("**");
        for (int i = 0; i < parts.Length; i++)
            tb.Inlines!.Add(new Run(parts[i].Replace("`", "")) { FontWeight = i % 2 == 1 ? FontWeight.SemiBold : FontWeight.Normal });
        return tb;
    }
}
