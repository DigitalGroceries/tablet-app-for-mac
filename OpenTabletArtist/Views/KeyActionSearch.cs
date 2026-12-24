using System;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;

namespace OpenTabletArtist.Views;

/// <summary>
/// V33 #293 (Digital Groceries 3 Dec 2026: "Can you add a search option in that menu that is smart enough to understand what action or
/// tool the user looks for, similar to the Home page search?"): "Search tool or action" at the top of a key's menu opens a small search box
/// beside the key. The user types in their own words ("colour picker", "bigger brush", "eyedroper"); the list under the box shows the
/// matching actions of the application chosen in the Application row (ActionSearch), each with its shortcut and its group. Clicking
/// one (or Return for the first) sets the key exactly as picking it from the sub-menus does. Escape closes the box.
/// </summary>
public static class KeyActionSearch
{
    internal const string FindItemName = "KeyActionsFind";
    internal const string BoxName = "ActionSearchBox";
    internal const string ResultsName = "ActionSearchResults";
    internal const string NothingName = "ActionSearchNothing";

    /// <summary>The menu item that opens the search box beside <paramref name="anchor"/>.</summary>
    public static MenuItem FindItem(ButtonBinding key, AppActionList list, Control? anchor) =>
        FindItem(list, key.ChooseActionAsync, anchor);

    /// <summary>V33 #303: the same item for anything that takes an action (a ring mode's pair, the centre button).</summary>
    public static MenuItem FindItem(AppActionList list, Func<AppAction, System.Threading.Tasks.Task> pick, Control? anchor, Func<AppAction, string>? label = null,
        Func<string, string?>? explainNone = null, bool includeOwn = false)
    {
        var item = new MenuItem
        {
            Header = Localizer.Te("tablet.key.find", "Search tool or action"),
            Name = FindItemName,
            Tag = KeyActionMenu.Tag,
        };
        item.Click += (_, _) =>
        {
            if (anchor == null) return;
            // Open after the menu has closed, so the box keeps the keyboard.
            Dispatcher.UIThread.Post(() => Open(list, pick, anchor, label, explainNone, includeOwn), DispatcherPriority.Background);
        };
        return item;
    }

    /// <summary>Shows the search box beside the key. Returns the flyout (tests).</summary>
    public static Flyout Open(ButtonBinding key, AppActionList list, Control anchor) => Open(list, key.ChooseActionAsync, anchor);

    public static Flyout Open(AppActionList list, Func<AppAction, System.Threading.Tasks.Task> pick, Control anchor, Func<AppAction, string>? label = null,
        Func<string, string?>? explainNone = null, bool includeOwn = false)
    {
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft, ShowMode = FlyoutShowMode.Standard };
        flyout.Content = Build(list, pick, () => flyout.Hide(), label, explainNone, includeOwn);
        flyout.ShowAt(anchor);
        return flyout;
    }

    /// <summary>The box and its list (no flyout), so tests can drive it.</summary>
    public static Control Build(ButtonBinding key, AppActionList list, Action close) => Build(list, key.ChooseActionAsync, close);

    /// <param name="label">V33 #303 (Digital Groceries' build 6 pictures: "Marker (⌥.)", "Track (Down)"): a ring pair's line names both halves and both keys.</param>
    /// <param name="explainNone">V33 #303 (Digital Groceries 3 Dec: when "Stop" exists in the app but not as a pair, say why instead of
    /// "Nothing found"): the words shown when nothing is found, or null for the usual line.</param>
    /// <param name="includeOwn">V36 item 64: also list the app's own menus (Radial menu, Colour palette) first when the words match;
    /// only where the pick sets a whole binding (ExpressKeys, pen buttons), not a ring mode's pair.</param>
    public static Control Build(AppActionList list, Func<AppAction, System.Threading.Tasks.Task> pick, Action close, Func<AppAction, string>? label = null,
        Func<string, string?>? explainNone = null, bool includeOwn = false)
    {
        var box = new TextBox
        {
            Name = BoxName,
            PlaceholderText = Localizer.Te("tablet.key.find_hint", "Type what it should do, for example: colour picker"),
            MinWidth = 380,
            FontSize = 15,
        };
        AutomationProperties.SetName(box, Localizer.Te("tablet.key.find", "Search tool or action"));
        var results = new StackPanel { Name = ResultsName, Spacing = 1 };
        var nothing = new TextBlock
        {
            Name = NothingName,
            Text = Localizer.Te("tablet.key.find_none", "Nothing found. Try other words, or pick from the list in the menu."),
            Foreground = (IBrush?)Application.Current?.FindResource("TextMutedBrush") ?? Brushes.Gray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(10, 6),
            MaxWidth = 380,
            IsVisible = false,
        };

        async void Pick(AppAction a)
        {
            close();
            try { await pick(a); }
            catch (Exception ex) { AppLog.Warn($"Couldn't set {list.App} action {a.Name}.", ex); }
        }

        void Refresh()
        {
            results.Children.Clear();
            var found = (includeOwn ? OwnActions.Find(box.Text) : Array.Empty<AppAction>()).Concat(ActionSearch.Find(box.Text, list)).ToList();
            nothing.IsVisible = !string.IsNullOrWhiteSpace(box.Text) && found.Count == 0;
            if (nothing.IsVisible)
                nothing.Text = explainNone?.Invoke(box.Text!)
                               ?? Localizer.Te("tablet.key.find_none", "Nothing found. Try other words, or pick from the list in the menu.");
            foreach (var a in found)
            {
                var line = new StackPanel { Spacing = 1 };
                line.Children.Add(new TextBlock
                {
                    Text = OwnActions.IsOwn(a) ? a.Name : label?.Invoke(a) ?? $"{a.Name}   ({AuxKeyBinding.DescribeCombo(a.Combo)})",
                    FontWeight = FontWeight.SemiBold,
                });
                line.Children.Add(new TextBlock
                {
                    Text = OwnActions.IsOwn(a) ? a.Group : $"{list.App} › {a.Group}",
                    FontSize = 13,
                    Foreground = (IBrush?)Application.Current?.FindResource("TextMutedBrush") ?? Brushes.Gray,
                });
                var b = new Button
                {
                    Content = line,
                    Tag = a,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Background = Brushes.Transparent,
                    Padding = new Thickness(10, 5),
                };
                AutomationProperties.SetName(b, a.Name);
                ToolTip.SetTip(b, a.Official);
                b.Click += (_, _) => Pick(a);
                results.Children.Add(b);
            }
        }

        box.TextChanged += (_, _) => Refresh();
        box.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Return)
            {
                if (results.Children.FirstOrDefault()?.Tag is AppAction first) Pick(first);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                close();
                e.Handled = true;
            }
        };
        box.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Input);

        var panel = new StackPanel { Spacing = 6, Width = 400 };
        panel.Children.Add(box);
        panel.Children.Add(new ScrollViewer { Content = results, MaxHeight = 420, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        panel.Children.Add(nothing);
        return panel;
    }
}
