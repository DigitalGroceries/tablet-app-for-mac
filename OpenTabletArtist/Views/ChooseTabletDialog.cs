using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OpenTabletArtist.Helpers;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.Views;

/// <summary>
/// TASKS #76: pick the tablet model to set up before it is plugged in (or a sample tablet). The list is the built-in
/// catalog of tablets the driver supports, searchable by model number or brand.
/// </summary>
internal static class ChooseTabletDialog
{
    /// <summary>Shows the picker. Returns the chosen tablet name, or null when cancelled.</summary>
    public static async Task<string?> ShowAsync(Window owner)
    {
        string? chosen = null;
        var all = SupportedTabletsCatalog.All;

        var search = new TextBox { Watermark = Localizer.Te("choose.search", "Search, for example Intuos 4, PTK-440 or Wacom") };
        var list = new ListBox { Height = 300, MinWidth = 440, SelectionMode = SelectionMode.Single };
        void Reload()
        {
            var items = Filter(all.Select(t => (t.Name, t.ActiveArea)), search.Text)
                .Select(t => new ListBoxItem
                {
                    Content = RowText(t.Name, t.Area),
                    Tag = t.Name,
                }).ToList();
            list.ItemsSource = items;
            if (items.Count > 0) list.SelectedIndex = 0;
        }
        Reload();
        search.TextChanged += (_, _) => Reload();

        var sample = new Button { Content = Localizer.Te("choose.sample", "Use a sample tablet"), Padding = new Thickness(14, 6) };
        var cancel = new Button { Content = Localizer.Te("app.cancel", "Cancel"), Padding = new Thickness(14, 6) };
        var setUp = new Button { Content = Localizer.Te("choose.setup", "Set up this tablet"), Padding = new Thickness(14, 6) };

        var dialog = new AppWindow
        {
            Title = Localizer.Te("choose.title", "Choose your tablet"),
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Spacing = 12,
                Children =
                {
                    new TextBlock
                    {
                        Text = Localizer.Te("choose.body",
                            "Set up your tablet now, even before you plug it in. Your settings are used as soon as it is connected. "
                            + "The model number is on the label on the back of the tablet (for example PTK-440)."),
                        TextWrapping = TextWrapping.Wrap,
                    },
                    search,
                    list,
                    new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                        Children =
                        {
                            sample,
                            new StackPanel
                            {
                                [Grid.ColumnProperty] = 2,
                                Orientation = Orientation.Horizontal,
                                Spacing = 8,
                                Children = { cancel, setUp },
                            },
                        },
                    },
                },
            },
        };

        sample.Click += (_, _) => { chosen = OfflineTablet.SampleTablet; dialog.Close(); };
        cancel.Click += (_, _) => dialog.Close();
        setUp.Click += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: string name }) { chosen = name; dialog.Close(); }
        };
        list.DoubleTapped += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: string name }) { chosen = name; dialog.Close(); }
        };

        await InWindowSheet.ShowDialogAsync(dialog, owner);
        return chosen;
    }

    /// <summary>V36 item 2 (Digital Groceries 23 Dec 2026, picture OK): what a row of the list says: the model name, then the family name people
    /// know it by when the name is only a code ("Wacom PTK-440  ·  Intuos4 4×6"), then the active area. The maker's name is not repeated.</summary>
    internal static string RowText(string name, string? area)
    {
        string text = name;
        if (Domain.TabletFamilyNames.For(name) is { Length: > 0 } family)
        {
            string maker = name.Split(' ')[0] + " ";
            text += "  ·  " + (family.StartsWith(maker, System.StringComparison.OrdinalIgnoreCase) ? family[maker.Length..] : family);
        }
        return string.IsNullOrWhiteSpace(area) ? text : $"{text}   ({area})";
    }

    /// <summary>Pure: the tablets whose name contains every word typed (any order, any case), so "ptk 440",
    /// "440" and "wacom ptk" all find the PTK-440. Unit-tested.</summary>
    internal static IEnumerable<(string Name, string Area)> Filter(IEnumerable<(string Name, string Area)> tablets, string? query)
    {
        var words = (query ?? "").Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return tablets;
        // V36 item 2: "intuos 4" also matches "480" and "4x5"; the tablets whose name holds the words together ("Intuos4") come first.
        var together = new System.Text.RegularExpressions.Regex(@"(?<![\p{L}\p{N}])" + string.Join(@"[\s-]*", words.Select(System.Text.RegularExpressions.Regex.Escape))
            + @"(?![\p{L}\p{N}])", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        bool Together((string Name, string Area) t) => together.IsMatch(t.Name + " " + (Domain.TabletFamilyNames.For(t.Name) ?? ""));
        var hits = tablets.Where(t =>
        {
            // V36 item 2: the family name counts too ("intuos 4", "bamboo", "graphire"), not only the model code.
            var family = Domain.TabletFamilyNames.For(t.Name) ?? "";
            var text = t.Name + " " + family;
            var compact = text.Replace("-", "").Replace(" ", "");
            return words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)
                               || compact.Contains(w, StringComparison.OrdinalIgnoreCase));
        });
        return hits.OrderBy(t => Together(t) ? 0 : 1);
    }
}
