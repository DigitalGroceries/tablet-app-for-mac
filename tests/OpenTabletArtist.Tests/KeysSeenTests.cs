using Avalonia.Input;
using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Version 31 test build 3: Scribble shows the last keys the app received (the owner's question of 30 Nov 2026).</summary>
public class KeysSeenTests
{
    [Fact]
    public void A_shortcut_is_written_the_Mac_way_and_a_plain_key_by_its_sign()
    {
        var k = new KeysSeen();
        Assert.True(k.Add(Key.Z, KeyModifiers.Meta, mac: true));
        Assert.True(k.Add(Key.Z, KeyModifiers.Meta | KeyModifiers.Shift, mac: true));
        Assert.True(k.Add(Key.OemCloseBrackets, KeyModifiers.None, mac: true));
        Assert.True(k.Add(Key.Space, KeyModifiers.None, mac: true));
        Assert.Equal("⌘Z  ⇧⌘Z  ]  Space", k.Text);
    }

    [Fact]
    public void A_modifier_alone_is_not_a_key()
    {
        var k = new KeysSeen();
        Assert.False(k.Add(Key.LWin, KeyModifiers.Meta, mac: true));
        Assert.False(k.Add(Key.LeftShift, KeyModifiers.Shift, mac: true));
        Assert.Equal("", k.Text);
    }

    [Fact]
    public void Only_the_last_twelve_are_kept_and_Clear_empties_the_line()
    {
        var k = new KeysSeen();
        for (int i = 0; i < 15; i++) k.Add(Key.A + i, KeyModifiers.None, mac: true);
        Assert.Equal(KeysSeen.Max, k.Text.Split("  ").Length);
        Assert.StartsWith("D", k.Text);
        k.Clear();
        Assert.Equal("", k.Text);
    }

    [Fact]
    public void Elsewhere_the_modifiers_are_spelled_out()
        => Assert.Equal("Ctrl+Shift+Z", KeysSeen.Format("Z", KeyModifiers.Control | KeyModifiers.Shift, mac: false));
}
