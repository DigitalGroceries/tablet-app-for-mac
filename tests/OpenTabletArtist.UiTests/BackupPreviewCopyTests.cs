using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V35 #351 (Digital Groceries 17 Dec 08:42, a backup's preview: "It shows lots of lines of data that can not be exported or even
/// selected and copied"): the preview's lines are one selectable text.</summary>
public class BackupPreviewCopyTests
{
    [AvaloniaFact]
    public void The_preview_lines_can_be_selected_and_copied()
    {
        _ = new ThemeViewModel();
        var vm = new BackupViewModel();
        vm.PreviewRows = new[] { new SettingsChangeRow("Changed  T - Touch Ring modes", true), new SettingsChangeRow("Same     Theme", false) };
        vm.HasPreview = true;
        var view = new BackupView { DataContext = vm };
        var w = new Window { Content = view, Width = 900, Height = 700 }; w.Show(); Dispatcher.UIThread.RunJobs();
        var lines = view.GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => t.Name == "PreviewLines");
        Assert.True(lines.IsEffectivelyVisible);
        Assert.Equal("Changed  T - Touch Ring modes\nSame     Theme", lines.Text);
        lines.SelectAll();
        Assert.Equal(lines.Text, lines.SelectedText);
        // V35 #351 (Digital Groceries 17 Dec, "yes add it" to the picture): a Copy all button next to Apply and Cancel
        var copy = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "CopyAllButton");
        Assert.True(copy.IsEffectivelyVisible);
        Assert.Equal("Copy all", copy.Content);
        w.Close();
    }
}
