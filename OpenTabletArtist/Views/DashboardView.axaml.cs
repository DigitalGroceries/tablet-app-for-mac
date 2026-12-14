using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain.Health;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;

using Avalonia;
using Avalonia.VisualTree;

namespace OpenTabletArtist.Views;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        ApplyLanguage();
        Localizer.LanguageChanged += ApplyLanguage;
        DetachedFromLogicalTree += (_, _) => Localizer.LanguageChanged -= ApplyLanguage;
        // Hidden developer affordance: right-clicking a synthetic ("developer-induced") Needs-attention
        // card offers a Dismiss. Real warnings raise no menu, so they can't be dismissed this way.
        AddHandler(ContextRequestedEvent, OnCardContextRequested, RoutingStrategies.Bubble);
        LayoutUpdated += (_, _) => PlaceMark();   // V33 #302
    }

    void ApplyLanguage()
    {
        Localizer.EnsureLoaded();
        if (LblYourTablets != null) LblYourTablets.Text = Localizer.T("home.your_tablets");
        if (HomeTabletsHint != null) HomeTabletsHint.Text = Localizer.Te("home.tablets_hint", "Click a tablet to choose it, double-click to open its settings.");   // V33 #306, build 10
        // TASKS #76: the no-tablet state and the copy-settings offer.
        if (LblNoTablets != null) LblNoTablets.Text = Localizer.Te("home.no_tablets", "No tablets connected or remembered");
        if (LblNoTabletsHint != null) LblNoTabletsHint.Text = Localizer.Te("home.no_tablets_hint",
            "Connect a tablet and it appears here, or choose your model and set it up now.");
        if (ChooseTabletButton != null) ChooseTabletButton.Content = Localizer.Te("notablet.choose", "Choose your tablet");
        if (OfflineOfferCopyButton != null) OfflineOfferCopyButton.Content = Localizer.Te("offer.copy", "Copy settings");
        if (OfflineOfferNotNowButton != null) OfflineOfferNotNowButton.Content = Localizer.Te("offer.not_now", "Not now");
    }

    private void OnCardContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is not Control src || src.DataContext is not HealthIssue { IsDeveloperInduced: true } issue)
            return;
        if (DataContext is not DashboardViewModel vm) return;

        var menu = new ContextMenu
        {
            ItemsSource = new[]
            {
                new MenuItem
                {
                    Header = "Dismiss (developer)",
                    Command = vm.DismissDeveloperIssueCommand,
                    CommandParameter = issue,
                },
            },
        };
        menu.Open(src);
        e.Handled = true;
    }

    /// <summary>Clicking a tablet card opens that tablet's settings (a double-click until V33 #306) — the per-card "edit" button
    /// was removed in favour of this (#tablet-card-mapping). A click on one of the card's buttons is
    /// handled by the button itself and won't reach here as a card activation.</summary>
    private void OnTabletCardTapped(object? sender, TappedEventArgs e)
    {
        // V33 #306, changed after Digital Groceries' build 9 test (3 Dec 2026: one click "switches to the tablet pen page which is not
        // what I want"): one click chooses the tablet and Home stays, its name turning yellow (#309); a double-click opens its settings.
        // A click on the card's own buttons (Forget, Add a new tablet, the ExpressKeys line) does only that button's job.
        if (OnCardButton(sender, e)) return;
        if (sender is Control { DataContext: TabletOverviewItemViewModel item } && item.ChooseCommand.CanExecute(null))
        {
            item.ChooseCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnTabletCardDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (OnCardButton(sender, e)) return;
        if (sender is Control { DataContext: TabletOverviewItemViewModel item } && item.OpenCommand.CanExecute(null))
        {
            item.OpenCommand.Execute(null);
            e.Handled = true;
        }
    }

    private static bool OnCardButton(object? sender, TappedEventArgs e) =>
        e.Source is Visual v && (v as Button ?? v.FindAncestorOfType<Button>()) is { } button
        && button.FindAncestorOfType<OpenTabletArtist.Controls.Entity>() == sender;

    // V32 build 3 (Digital Groceries' screenshot, 1 Dec 2026): the card's "Double-click to open this tablet's settings" hint was
    // already open when the pen reached the red Forget button (the pen always crosses the card first), so it stayed. Over the
    // card's buttons the hint is taken away (which closes it) and given back when the pen leaves the button.
    private void OnCardButtonPointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is not Control button || button.FindAncestorOfType<OpenTabletArtist.Controls.Entity>() is not { } card) return;
        if (ToolTip.GetTip(card) is { } tip) { _cardHint = tip; ToolTip.SetTip(card, null); }
    }

    private void OnCardButtonPointerExited(object? sender, PointerEventArgs e)
    {
        if (sender is not Control button || button.FindAncestorOfType<OpenTabletArtist.Controls.Entity>() is not { } card) return;
        if (ToolTip.GetTip(card) is null && _cardHint is { } tip) ToolTip.SetTip(card, tip);
    }

    private object? _cardHint;

    /// <summary>V33 #302 (Digital Groceries 3 Dec 2026: "the logo should sit at its lowest point on the same line as the Your tablets
    /// frame"): the mark's bottom is level with the bottom of the tablets frame; with no tablets listed it sits at the page's foot.</summary>
    internal void PlaceMark()
    {
        if (DigitalGroceriesMark is not { } mark) return;
        double top;
        if (HomeTabletsBox is { IsEffectivelyVisible: true } box && box.Bounds.Height > 0
            && box.TranslatePoint(new Avalonia.Point(0, box.Bounds.Height), this) is { } bottom)
            top = bottom.Y - mark.Height;
        else
            top = Bounds.Height - mark.Height;
        top = System.Math.Max(0, top);
        // TASKS #335 (Digital Groceries 14 Dec 2026: the logo "starts with low resolution and then updates to better"): a shift of a
        // fraction of a screen pixel makes the logo's edges fall between pixels and look soft, so place it on whole screen pixels.
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        if (scale > 0) top = System.Math.Round(top * scale) / scale;
        // A render shift, not a margin: a margin made the page measure again, which moved the frame and the mark again
        // ("Infinite layout loop detected" in the picture tests, 3 Dec 2026). A render shift never changes the layout.
        if (mark.RenderTransform is not Avalonia.Media.TranslateTransform shift)
            mark.RenderTransform = shift = new Avalonia.Media.TranslateTransform();
        if (System.Math.Abs(shift.Y - top) > 0.01) shift.Y = top;
    }
}
