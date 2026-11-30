using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>Version 31 (Digital Groceries, 30 Nov 2026): Home has a "Donation" button just above "Check for updates now".
/// It opens the website's Support page and its text has the green of CONNECTED.</summary>
public class DonationButtonTests
{
    [AvaloniaFact]
    public void Home_has_the_Donation_button_above_Check_for_updates_and_it_opens_the_Support_page()
    {
        var vm = new AboutViewModel();
        var view = new AboutView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 700 };
        window.Show();
        var donation = view.GetVisualDescendants().OfType<Button>().First(b => b.Name == "DonationButton");
        var check = view.GetVisualDescendants().OfType<Button>().First(b => b.Name == "CheckForUpdatesButton");
        Assert.Equal("https://digitalgroceries.github.io/tablet-app-for-mac/support/", AppLinks.Support);
        Assert.Equal(AppLinks.Support, donation.CommandParameter);
        Assert.NotNull(donation.Command);
        var top = donation.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value.Y + donation.Bounds.Height;
        var below = check.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value.Y;
        Assert.True(top <= below + 0.5, $"Donation ends at {top}, Check for updates starts at {below}");
        var text = donation.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "DonationText");
        Assert.Equal(vm.DonationLabel, text.Text);
        Assert.True(view.TryFindResource("ConnectedTextBrush", view.ActualThemeVariant, out var green));
        Assert.Same(green, text.Foreground);
        window.Close();
    }
}
