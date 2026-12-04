using System;
using System.Collections.Generic;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 build 12 (Digital Groceries 4 Dec 2026, after importing onto Agent K's PTH-460: "It restarted with my tablet connected and not
/// Agent Ks as it was before the import"): after the app's own restart the chosen tablet comes back, plugged in or not.</summary>
[Collection("AppSettings")]
public class ReopenTabletTests : IDisposable
{
    public ReopenTabletTests() => AppSettings.Remove(ReopenTablet.Key);
    public void Dispose() => AppSettings.Remove(ReopenTablet.Key);

    private static TabletPageViewModel Page() => new(_ => new TabletDetailViewModel(), () => null, _ => { });

    private static IReadOnlyList<(string, bool)> Both => new List<(string, bool)> { ("Wacom PTK-440", true), ("Wacom PTH-460", false) };

    [Fact]
    public void After_the_apps_own_restart_the_chosen_tablet_comes_back_though_another_is_plugged_in()
    {
        ReopenTablet.Note("Wacom PTH-460");
        var vm = Page();
        vm.SetTablets(Both);
        Assert.Equal("Wacom PTH-460", vm.SelectedTablet?.Name);
        Assert.Null(AppSettings.Get(ReopenTablet.Key));              // used once

        var next = Page();                                            // the next ordinary start: the plugged-in tablet
        next.SetTablets(Both);
        Assert.Equal("Wacom PTK-440", next.SelectedTablet?.Name);
    }

    [Fact]
    public void An_old_note_is_ignored_and_removed()
    {
        AppSettings.Set(ReopenTablet.Key, DateTime.UtcNow.AddMinutes(-10).Ticks + "|Wacom PTH-460");
        var vm = Page();
        vm.SetTablets(Both);
        Assert.Equal("Wacom PTK-440", vm.SelectedTablet?.Name);
        Assert.Null(AppSettings.Get(ReopenTablet.Key));
    }

    [Fact]
    public void A_note_for_a_tablet_not_listed_yet_waits_for_the_next_list()
    {
        ReopenTablet.Note("Wacom PTH-460");
        Assert.Null(ReopenTablet.Take(new[] { "Wacom PTK-440" }));
        Assert.Equal("Wacom PTH-460", ReopenTablet.Take(new[] { "Wacom PTK-440", "Wacom PTH-460" }));
    }
}
