using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using OpenTabletArtist.ViewModels;

namespace OpenTabletArtist.Views;

public partial class BackupView : UserControl
{
    public BackupView() => InitializeComponent();

    private BackupViewModel? Vm => DataContext as BackupViewModel;

    /// <summary>V35 #351: Copy all puts every preview line on the clipboard (to paste into an email or a note).</summary>
    private async void OnCopyAll(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (Vm is not { } vm || string.IsNullOrEmpty(vm.PreviewText)) return;
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            await clipboard.SetTextAsync(vm.PreviewTitle + "\n" + vm.PreviewText);
            OpenTabletArtist.Services.ActionConfirmation.Show("confirm.copied", "Copied");
            OpenTabletArtist.Services.AppLog.Info($"Backup preview: Copy all ({vm.PreviewRows.Count} lines).");
        }
        catch (System.Exception ex) { OpenTabletArtist.Services.AppLog.Warn("Backup preview: Copy all failed.", ex); }
    }

    // The macOS save/open panels follow the system's light/dark appearance.
    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm && TopLevel.GetTopLevel(this)?.StorageProvider is { } storage)
            await BackupPickers.ExportAsync(vm, storage);
    }

    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm && TopLevel.GetTopLevel(this)?.StorageProvider is { } storage)
            await BackupPickers.ImportAsync(vm, storage);
    }
}
