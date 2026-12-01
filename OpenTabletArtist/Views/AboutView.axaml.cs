using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using OpenTabletArtist.ViewModels;

namespace OpenTabletArtist.Views;

// (The inline-link plumbing that used to live here went with the Help card. Avalonia has no inline
// hyperlink, so making one phrase of a paragraph clickable meant hit-testing the pointer against that
// run's character range in the text layout — about fifty lines of it, for one sentence. The help text is
// a manual page now, reached by an ordinary link in RESOURCES, so none of it is needed.)
public partial class AboutView : UserControl
{
    public AboutView() => InitializeComponent();

    /// <summary>Version 31 test build 4 (the owner, 1 Dec 2026): the "Tell a friend" frame opens on the far left, directly
    /// under the Home button, over the search box. Where there is no search box (tests, another page) it opens under
    /// its own button, leftwards.</summary>
    private void OnRecommendClick(object? sender, RoutedEventArgs e)
    {
        if (Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(RecommendButton) is not Flyout frame) return;
        if (frame.Content is Control content) content.DataContext = DataContext;   // the frame's texts come from this page
        var search = TopLevel.GetTopLevel(this) is Avalonia.Visual top
            ? Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(top).OfType<SettingSearchBox>().FirstOrDefault(b => b.IsEffectivelyVisible)
            : null;
        if (search != null)
        {
            frame.Placement = PlacementMode.AnchorAndGravity;
            frame.PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft;
            frame.PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight;
            // Build 4's frame was narrower than the search box; build 5's guess at the width made it wider than its own
            // window allows, so the text was cut and Copy was pushed out of sight (the owner, 1 Dec 2026: "squished").
            // Now it is measured: the frame's window is as wide as the search box, and the text inside is that minus the
            // window's own padding and edge.
            if (frame.Content is Control c) c.Width = 400;
            frame.ShowAt(search);
            FitRecommendFrame(frame, search.Bounds.Width);
        }
        else
        {
            frame.Placement = PlacementMode.BottomEdgeAlignedRight;
            frame.ShowAt(RecommendButton);
        }
    }

    internal static void FitRecommendFrame(Flyout frame, double width)
    {
        if (frame.Content is not Control c || width < 300) return;
        var presenter = Avalonia.VisualTree.VisualExtensions.GetVisualAncestors(c).OfType<FlyoutPresenter>().FirstOrDefault();
        if (presenter == null) return;
        presenter.MaxWidth = width;
        presenter.MinWidth = width;
        Avalonia.Controls.ScrollViewer.SetHorizontalScrollBarVisibility(presenter, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        c.Width = width - presenter.Padding.Left - presenter.Padding.Right - presenter.BorderThickness.Left - presenter.BorderThickness.Right;
    }

    /// <summary>Version 31 test build 3: copy the recommendation, with the download address, for the user to send.</summary>
    private async void OnRecommendCopy(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (DataContext is not AboutViewModel vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            await clipboard.SetTextAsync(vm.RecommendText);
            OpenTabletArtist.Services.AppLog.Info("Home: the recommendation text was copied.");
            OpenTabletArtist.Services.ActionConfirmation.Show("confirm.copied", "Copied");
        }
        catch (System.Exception ex) { OpenTabletArtist.Services.AppLog.Warn("Home: couldn't copy the recommendation text", ex); }
    }
}
