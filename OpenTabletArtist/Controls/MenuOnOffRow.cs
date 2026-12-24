using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.Controls;

/// <summary>
/// The Off / On switch row at the top of the Colour palette and Radial menu windows (V36 item 57, the owner 24 Dec 2026: "The two
/// menus when clicked should open the same popup menus as before with the addition of On Off switch in each menu"). One row, made
/// once and used by both windows (style guide 1b). The switch changes the same setting as the page's switch for that menu.
/// </summary>
public static class MenuOnOffRow
{
    public static StackPanel Make(string label, bool on, Action<bool> set)
    {
        var sw = new ToggleSwitch { IsChecked = on, OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        sw.IsCheckedChanged += (_, _) => set(sw.IsChecked == true);
        Avalonia.Automation.AutomationProperties.SetName(sw, label);
        return new StackPanel
        {
            Name = "MenuOnOffRow", Orientation = Orientation.Horizontal, Spacing = 6,
            Children =
            {
                new TextBlock { Text = label, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) },
                new TextBlock { Text = Localizer.Te("tablet.switch.off", "Off"), VerticalAlignment = VerticalAlignment.Center },
                sw,
                new TextBlock { Text = Localizer.Te("tablet.switch.on", "On"), VerticalAlignment = VerticalAlignment.Center },
            },
        };
    }

    /// <summary>Puts the row on top of a window's content.</summary>
    public static void AddTo(Window window, string label, bool on, Action<bool> set)
    {
        var row = Make(label, on, set);
        row.Margin = new Thickness(24, 14, 24, 0);
        DockPanel.SetDock(row, Dock.Top);
        var old = window.Content as Control;
        window.Content = null;
        var dock = new DockPanel { LastChildFill = true };
        dock.Children.Add(row);
        if (old != null) dock.Children.Add(old);
        window.Content = dock;
    }
}
