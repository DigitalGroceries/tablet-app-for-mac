using System;
using System.Threading.Tasks;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 #286 (Digital Groceries 2 Dec 2026: "next to each ExpressKey can be added a custom label reminding the user what
/// this button do"): each key's own name, per table.</summary>
public class KeyNameStoreTests
{
    private static string Tablet => "TestTablet-KeyName-" + Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public void NamesAreKeptPerTable_AllAndEachApplicationSeparately()
    {
        var t = Tablet;
        var all = KeyNameStore.ScopeOf(AuxKeyOffStore.ScopeKey(t));
        var logic = KeyNameStore.ScopeOf(AuxKeyOffStore.ScopeKey(t, appBundleId: "com.apple.logic10"));
        Assert.Equal($"KeyNames:{t}", all);
        Assert.Equal($"KeyNames:{t}:app:com.apple.logic10", logic);
        try
        {
            KeyNameStore.Set(logic, 1, "Play / Stop");
            KeyNameStore.Set(logic, 5, "Metronome");
            KeyNameStore.Set(all, 1, "Undo");
            Assert.Equal("Play / Stop", KeyNameStore.Load(logic)[1]);
            Assert.Equal("Metronome", KeyNameStore.Load(logic)[5]);
            Assert.Equal("Undo", KeyNameStore.Load(all)[1]);
            Assert.False(KeyNameStore.Load(all).ContainsKey(5));
        }
        finally { AppSettings.Remove(all); AppSettings.Remove(logic); }
    }

    [Fact]
    public void ABlankName_RemovesIt_AndTheLastOneRemovesTheEntry()
    {
        var scope = KeyNameStore.ScopeOf(AuxKeyOffStore.ScopeKey(Tablet));
        try
        {
            KeyNameStore.Set(scope, 2, "Record");
            Assert.Null(KeyNameStore.Set(scope, 2, "   "));
            Assert.Empty(KeyNameStore.Load(scope));
            Assert.True(string.IsNullOrEmpty(AppSettings.Get(scope)));
        }
        finally { AppSettings.Remove(scope); }
    }

    [Theory]
    [InlineData("  Play / Stop  ", "Play / Stop")]
    [InlineData("Go to\nBeginning", "Go to Beginning")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Names_AreOneTrimmedLine(string? typed, string? kept) => Assert.Equal(kept, KeyNameStore.Clean(typed));

    [Fact]
    public void ALongName_IsCut()
    {
        var kept = KeyNameStore.Clean(new string('x', 100))!;
        Assert.Equal(KeyNameStore.MaxLength, kept.Length);
    }

    [Fact]
    public void ANewApplication_StartsWithAllsNames()
    {
        var t = Tablet;
        var all = KeyNameStore.ScopeOf(AuxKeyOffStore.ScopeKey(t));
        var app = KeyNameStore.ScopeOf(AuxKeyOffStore.ScopeKey(t, appBundleId: "com.example.app"));
        try
        {
            KeyNameStore.Set(all, 3, "Brush");
            KeyNameStore.CopyScope(all, app);
            Assert.Equal("Brush", KeyNameStore.Load(app)[3]);
        }
        finally { AppSettings.Remove(all); AppSettings.Remove(app); }
    }

    [Fact]
    public async Task ANamedKey_ShowsItsName_WithTheNumberAndShortcutUnderIt()
    {
        string? saved = "unset";
        var key = new ButtonBinding(1, new AuxBinding(AuxKind.Keyboard, new AuxCombo(false, false, false, "Space"), AuxKeyBinding.None, AuxKeyBinding.None),
            false, "", canEdit: true, applyBinding: (_, _) => Task.CompletedTask, keyOn: true,
            applyName: (_, n) => { saved = n; return Task.FromResult(n); });
        Assert.Equal("Button 1", key.Label);
        Assert.True(key.ShowNameItem);
        Assert.False(key.ShowRemoveName);

        key.StartNamingCommand.Execute(null);
        Assert.True(key.IsNaming);
        key.NameDraft = "Play / Stop";
        await key.SaveNameCommand.ExecuteAsync(null);

        Assert.False(key.IsNaming);
        Assert.Equal("Play / Stop", saved);
        Assert.Equal("Play / Stop", key.Label);
        Assert.Equal("Button 1 · " + key.Summary, key.SummaryLine);
        Assert.True(key.ShowRemoveName);

        await key.RemoveNameCommand.ExecuteAsync(null);
        Assert.Null(saved);
        Assert.Equal("Button 1", key.Label);
        Assert.Equal(key.Summary, key.SummaryLine);
    }

    [Fact]
    public void CancelKeepsTheOldName()
    {
        var key = new ButtonBinding(2, AuxBinding.Unbound, false, "", canEdit: true, applyBinding: (_, _) => Task.CompletedTask, keyOn: true,
            customName: "Record", applyName: (_, n) => Task.FromResult(n));
        key.StartNamingCommand.Execute(null);
        Assert.Equal("Record", key.NameDraft);
        key.NameDraft = "something else";
        key.CancelNamingCommand.Execute(null);
        Assert.Equal("Record", key.Label);
    }

    [Fact]
    public void RingDirectionRows_DoNotOfferNaming()
    {
        var row = new ButtonBinding(1, AuxBinding.Unbound, false, "", canEdit: true, applyBinding: (_, _) => Task.CompletedTask, label: "Clockwise");
        Assert.False(row.ShowNameItem);
        Assert.Equal("Clockwise", row.Label);
    }
}
