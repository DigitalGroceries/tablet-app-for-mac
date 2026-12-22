using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V32 (Digital Groceries, 1 Dec 2026: "That text font is so small I couldnt see it to find it" ... "Do them all"): three
/// small text fixes he agreed to.</summary>
[Collection("InWindowSheet")]   // V36 44d: sheet tests share InWindowSheet's state and the one UI thread; run them one at a time
public class SmallTextFixesTests
{
    [AvaloniaFact]
    public void No_key_selected_is_upright_and_readable()
    {
        var dialog = new BindingEditorDialog(new BindingEditorViewModel(AuxBinding.Unbound, "Button 1"));
        dialog.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); dialog.UpdateLayout(); }
        var text = dialog.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "NoKeySelectedText");
        Assert.True(text.IsEffectivelyVisible);
        Assert.Equal(FontStyle.Normal, text.FontStyle);   // a slanted last letter was cut off
        Assert.True(text.FontSize >= 14, $"font {text.FontSize}");
        Assert.True(text.Bounds.Width >= text.DesiredSize.Width - 0.5, "the whole text fits");
        // the Mouse tab's choice reads like its neighbours: Left click, Right click ... Double click
        var mouse = dialog.GetVisualDescendants().OfType<RadioButton>().Select(r => r.Content as string).Where(c => c != null).ToList();
        Assert.Contains("Double click", mouse);
        Assert.DoesNotContain("Double Click", mouse);
        dialog.Close();
    }

    [AvaloniaFact]
    public void The_hover_limit_heading_is_plain_text()
    {
        var view = new TabletDetailView { DataContext = new TabletDetailViewModel() };
        var w = new Window { Content = view, Width = 1100, Height = 800 }; w.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var label = view.FindControl<TextBlock>("LblHoverLimit")!;
        Assert.DoesNotContain("SectionLabel", label.Classes);
        Assert.Equal(0, label.LetterSpacing);
        Assert.True(label.FontSize >= 13, $"font {label.FontSize}");
        w.Close();
    }
}
