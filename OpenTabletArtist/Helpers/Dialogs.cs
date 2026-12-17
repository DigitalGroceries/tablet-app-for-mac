using System;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Views;

using OpenTabletArtist.Services;

namespace OpenTabletArtist.Helpers;

public enum UnsavedSettingsChoice { Cancel, Save, Continue }

public static class Dialogs
{
    /// <summary>Version 2: the quit prompt (Save / Don't Save / Cancel).</summary>
    public const string QuitPromptText = "Save changes before quitting? If the driver isn't running, they are kept and restored next time you open the app.";

    public static async Task<UnsavedSettingsChoice> ShowUnsavedSettingsAsync(bool forQuit = false)
    {
        var parent = GetMainWindow();
        if (parent is null) return UnsavedSettingsChoice.Cancel;
        if (parent is MainWindow main) main.BringToFront("unsaved-settings question");
        var choice = UnsavedSettingsChoice.Cancel;
        var cancel = new Button { Content = Localizer.T("app.cancel") };
        var discard = new Button { Content = forQuit ? Localizer.T("save.dont_save") : Localizer.T("save.continue_without") };
        var save = new Button { Content = Localizer.T("save.button") };
        var dialog = new AppWindow
        {
            Title = forQuit ? Localizer.T("save.dialog.quit_title") : Localizer.T("save.dialog.unsaved_title"),
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 20,
                Children =
                {
                    new TextBlock
                    {
                        Text = forQuit ? Localizer.T("save.dialog.quit_body") : Localizer.T("save.dialog.unsaved_body"),
                        TextWrapping = TextWrapping.Wrap,
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8, Children = { cancel, discard, save },
                    },
                },
            },
        };
        cancel.Click += (_, _) => dialog.Close();
        discard.Click += (_, _) => { choice = UnsavedSettingsChoice.Continue; dialog.Close(); };
        save.Click += (_, _) => { choice = UnsavedSettingsChoice.Save; dialog.Close(); };
        await OpenTabletArtist.Helpers.InWindowSheet.ShowDialogAsync(dialog, parent);
        return choice;
    }

    public static Window? GetMainWindow() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    public static async Task ShowMessageAsync(string title, string message, Window? parent = null)
    {
        parent ??= GetMainWindow();

        var copyBtn = new Button { Content = "Copy", Padding = new Thickness(18, 8), FontSize = 13 };
        var okBtn = new Button { Content = "OK", Padding = new Thickness(24, 8), FontSize = 13 };

        var dialog = new AppWindow
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Children =
                {
                    // Selectable so the text can also be picked out by hand; the Copy button grabs it all.
                    new SelectableTextBlock
                    {
                        Text = message,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 0, 0, 20),
                        FontSize = 13
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { copyBtn, okBtn }
                    }
                }
            }
        };

        okBtn.Click += (_, _) => dialog.Close();
        // Copy the title + message so it's easy to paste into a bug report / chat. Uses Avalonia's
        // cross-platform clipboard (works on macOS, unlike the Win32-only ClipboardText service).
        copyBtn.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(copyBtn)?.Clipboard is { } clipboard)
            {
                try
                {
                    await clipboard.SetTextAsync($"{title}\n\n{message}");
                    // Icon + label confirmation instead of a font checkmark (#551).
                    var check = Application.Current?.TryFindResource("IconCheckCircle", out var g) == true
                        ? g as Geometry : null;
                    // #593: the check-circle icon conveys success, not a green color.
                    var ok = Application.Current?.TryFindResource("TextPrimaryBrush", out var b) == true
                        && b is IBrush ib ? ib : Brushes.Gray;
                    copyBtn.Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 6,
                        Children =
                        {
                            new PathIcon { Data = check, Width = 13, Height = 13, Foreground = ok,
                                           VerticalAlignment = VerticalAlignment.Center },
                            new TextBlock { Text = "Copied", VerticalAlignment = VerticalAlignment.Center },
                        },
                    };
                }
                catch { /* best-effort */ }
            }
        };

        if (parent != null)
            await OpenTabletArtist.Helpers.InWindowSheet.ShowDialogAsync(dialog, parent);
    }

    public static Task<bool> ShowConfirmAsync(string title, string message, Window? parent = null)
        => ShowConfirmAsync(title, message, "Yes", "No", parent);

    /// <summary>Version 14: the same confirm with its own button words (e.g. "Tablet configs" / "Close").
    /// <paramref name="cancelIsDefault"/> makes the No/Cancel button the Enter default (and Escape still
    /// cancels via <see cref="Button.IsCancel"/>) — use for destructive confirms like Restore factory.</summary>
    public static async Task<bool> ShowConfirmAsync(string title, string message, string yesText, string noText,
        Window? parent = null, bool cancelIsDefault = false)
    {
        parent ??= GetMainWindow();
        bool result = false;

        var yesBtn = new Button { Content = yesText, Padding = new Thickness(24, 8), FontSize = 13, IsDefault = !cancelIsDefault };
        var noBtn = new Button { Content = noText, Padding = new Thickness(24, 8), FontSize = 13, IsCancel = true, IsDefault = cancelIsDefault };
        // Same chrome as the rest of the app's sheets: accent for the action, ghost for cancel (#22).
        if (Application.Current?.TryFindResource("AccentButton", out var accent) == true && accent is ControlTheme accentTheme)
            yesBtn.Theme = accentTheme;
        if (Application.Current?.TryFindResource("GhostButton", out var ghost) == true && ghost is ControlTheme ghostTheme)
            noBtn.Theme = ghostTheme;

        var dialog = new AppWindow
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Children =
                {
                    new TextBlock
                    {
                        Text = message,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 0, 0, 20),
                        FontSize = 13
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        // Affirmative / destructive first (#502); Cancel on the right as Escape/default when asked.
                        Children = { yesBtn, noBtn }
                    }
                }
            }
        };

        noBtn.Click += (_, _) => { result = false; dialog.Close(); };
        yesBtn.Click += (_, _) => { result = true; dialog.Close(); };

        if (parent != null)
            await OpenTabletArtist.Helpers.InWindowSheet.ShowDialogAsync(dialog, parent);

        return result;
    }

    /// <summary>V35 #349 (Digital Groceries' build 1 test, 16 Dec 2026: closing "Use these settings for your tablet?" with x imported
    /// the file): a question with two answers where closing it (x or Escape) is a third answer, "neither". Returns true for
    /// <paramref name="yesText"/>, false for <paramref name="noText"/>, null when the window is closed without a choice.</summary>
    public static async Task<bool?> ShowChoiceAsync(string title, string message, string yesText, string noText, Window? parent = null)
    {
        parent ??= GetMainWindow();
        bool? result = null;
        var yesBtn = new Button { Content = yesText, Padding = new Thickness(24, 8), FontSize = 13, IsDefault = true };
        var noBtn = new Button { Content = noText, Padding = new Thickness(24, 8), FontSize = 13 };   // not Escape: Escape = neither
        if (Application.Current?.TryFindResource("AccentButton", out var accent) == true && accent is ControlTheme accentTheme)
            yesBtn.Theme = accentTheme;
        if (Application.Current?.TryFindResource("GhostButton", out var ghost) == true && ghost is ControlTheme ghostTheme)
            noBtn.Theme = ghostTheme;
        var dialog = new AppWindow
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 20), FontSize = 13 },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { yesBtn, noBtn }
                    }
                }
            }
        };
        dialog.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) { result = null; dialog.Close(); e.Handled = true; } };
        noBtn.Click += (_, _) => { result = false; dialog.Close(); };
        yesBtn.Click += (_, _) => { result = true; dialog.Close(); };
        if (parent != null)
            await OpenTabletArtist.Helpers.InWindowSheet.ShowDialogAsync(dialog, parent);
        return result;
    }

    public static async Task<string?> ShowInputAsync(string title, string prompt, string defaultValue = "", Window? parent = null)
    {
        parent ??= GetMainWindow();
        string? result = null;

        var textBox = new TextBox
        {
            Text = defaultValue,
            FontSize = 13,
            Margin = new Thickness(0, 8, 0, 20)
        };

        var dialog = new AppWindow
        {
            Title = title,
            Width = 400,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Children =
                {
                    new TextBlock
                    {
                        Text = prompt,
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 13
                    },
                    textBox,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children =
                        {
                            // Windows convention: the affirmative action goes first/left (#502).
                            new Button { Content = "OK", Padding = new Thickness(24, 8), FontSize = 13 },
                            new Button { Content = "Cancel", Padding = new Thickness(24, 8), FontSize = 13 }
                        }
                    }
                }
            }
        };

        var panel = (StackPanel)dialog.Content;
        var btnPanel = (StackPanel)panel.Children[2];
        var okBtn = (Button)btnPanel.Children[0];
        var cancelBtn = (Button)btnPanel.Children[1];

        cancelBtn.Click += (_, _) => dialog.Close();
        okBtn.Click += (_, _) => { result = textBox.Text; dialog.Close(); };

        if (parent != null)
            await OpenTabletArtist.Helpers.InWindowSheet.ShowDialogAsync(dialog, parent);

        return result;
    }

}
