using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Helpers;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.Views;

/// <summary>Pick running apps or browse for .app bundles to add Application-row profiles.
/// Version 14: several at once — hold Command to select more than one, in the list and in the Finder browser.</summary>
internal static class AddApplicationDialog
{
    public static async Task<IReadOnlyList<MacAppCandidate>> ShowAsync(Window owner)
    {
        var chosen = new List<MacAppCandidate>();
        var list = new ListBox
        {
            Height = 280,
            MinWidth = 420,
            // Command-click (Shift-click for a range) picks several apps; macOS's usual list behaviour.
            SelectionMode = SelectionMode.Multiple,
        };
        void Reload()
        {
            var items = MacFrontmostApp.RunningApps()
                .Select(a => new ListBoxItem
                {
                    Content = string.IsNullOrEmpty(a.AppPath)
                        ? $"{a.DisplayName}  ({a.BundleId})"
                        : $"{a.DisplayName}  ({a.BundleId})",
                    Tag = a,
                }).ToList();
            list.ItemsSource = items;
            if (items.Count > 0) list.SelectedIndex = 0;
        }
        Reload();

        var browse = new Button { Content = Localizer.T("tablet.app.browse"), Padding = new Thickness(14, 6) };
        var cancel = new Button { Content = Localizer.T("app.cancel"), Padding = new Thickness(14, 6) };
        var add = new Button { Content = Localizer.T("tablet.app.add"), Padding = new Thickness(14, 6) };

        var dialog = new AppWindow
        {
            Title = Localizer.T("tablet.app.add_title"),
            Width = 480,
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
                        Text = Localizer.T("tablet.app.add_body"),
                        TextWrapping = TextWrapping.Wrap,
                    },
                    list,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { browse, cancel, add },
                    },
                },
            },
        };

        browse.Click += async (_, _) =>
        {
            var storage = owner.StorageProvider;
            var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = Localizer.T("tablet.app.browse_title"),
                AllowMultiple = true,
            });
            var paths = folders.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!).ToList();
            if (paths.Count == 0) return;
            // Users often pick the .app itself (treated as a folder on macOS).
            var picked = Pick(paths, MacFrontmostApp.FromAppPath);
            if (picked.Count == 0)
            {
                // V33 #282: a folder holding several applications isn't guessed; say so and name them.
                var several = paths.Select(AppsInside).FirstOrDefault(a => a.Count > 1);
                await Dialogs.ShowMessageAsync(Localizer.T("tablet.app.add_title"),
                    several != null
                        ? Localizer.Te("tablet.app.browse_several", "That folder holds several applications: {apps}. Choose the one you want.")
                            .Replace("{apps}", string.Join(", ", several.Select(a => Path.GetFileNameWithoutExtension(a))), StringComparison.Ordinal)
                        : Localizer.T("tablet.app.browse_invalid"),
                    dialog);
                return;
            }
            chosen.AddRange(picked);
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        add.Click += (_, _) =>
        {
            var selected = (list.SelectedItems?.OfType<ListBoxItem>() ?? Enumerable.Empty<ListBoxItem>())
                .Select(i => i.Tag).OfType<MacAppCandidate>().ToList();
            if (selected.Count == 0) return;
            chosen.AddRange(Distinct(selected));
            dialog.Close();
        };

        await OpenTabletArtist.Helpers.InWindowSheet.ShowDialogAsync(dialog, owner);
        return chosen;
    }

    /// <summary>Turns picked .app paths into candidates, skipping anything that isn't an app and duplicates.
    /// Pure apart from <paramref name="fromPath"/>; unit-tested.</summary>
    internal static IReadOnlyList<MacAppCandidate> Pick(IEnumerable<string> paths, Func<string, MacAppCandidate?> fromPath,
        Func<string, IReadOnlyList<string>>? appsInside = null)
        => Distinct(paths.Select(p => fromPath(p) ?? (OnlyAppIn(p, appsInside ?? AppsInside) is { } one ? fromPath(one) : null))
            .OfType<MacAppCandidate>());

    /// <summary>V33 #282 (Digital Groceries, 2 Dec 2026: he picked the "Adobe Illustrator 2027" folder, not the .app inside it, and got "That
    /// does not look like a macOS application"): a folder holding exactly one application stands for that application. A folder with
    /// several is not guessed (see <see cref="AppsInside"/> and the dialog's message).</summary>
    internal static string? OnlyAppIn(string folder, Func<string, IReadOnlyList<string>> appsInside) =>
        folder.TrimEnd('/').EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? null
        : appsInside(folder) is { Count: 1 } apps ? apps[0] : null;

    /// <summary>The applications (.app) directly inside <paramref name="folder"/>, by name.</summary>
    internal static IReadOnlyList<string> AppsInside(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateDirectories(folder, "*.app").OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList()
                : Array.Empty<string>();
        }
        catch (Exception ex) { AppLog.Warn($"Add application: couldn't look inside {folder}.", ex); return Array.Empty<string>(); }
    }

    /// <summary>One entry per bundle id, first one wins (case-insensitive, like the profile store).</summary>
    internal static IReadOnlyList<MacAppCandidate> Distinct(IEnumerable<MacAppCandidate> candidates)
        => candidates.Where(c => !string.IsNullOrWhiteSpace(c.BundleId))
            .GroupBy(c => c.BundleId, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First()).ToList();
}
