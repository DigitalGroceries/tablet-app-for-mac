using System.IO;
using System.Linq;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 74 (the owner, 25 Dec 2026: "Excape keyboard key should not close any floating menu. The floating keyboard , colour palette
/// and radial menu can be closed ONLY by their own X buttons or a pen button or a tablet expresskey that is set to close them."). From V29 the
/// radial menu's and the palette's windows read the Esc key every 33 ms and closed on it. Nothing may read it for that again.</summary>
public class EscClosesNoFloatingMenuTests
{
    static string Root()
    {
        var d = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "TABLET-APP-CHANGES.md"))) d = d.Parent;
        Assert.NotNull(d);
        return d!.FullName;
    }

    [Theory]
    [InlineData("OpenTabletArtist/Services/RadialMenuOverlay.cs")]
    [InlineData("OpenTabletArtist/Services/FloatingKeyboard.cs")]
    [InlineData("OpenTabletArtist/Services/MacDesktop.cs")]
    [InlineData("plugins/OpenTabletArtist.Dynamics/RadialMenu.cs")]
    [InlineData("plugins/OpenTabletArtist.Dynamics/FloatingKeyboard.cs")]
    public void No_floating_menu_code_reads_the_Esc_key(string file)
    {
        var code = string.Join("\n", File.ReadAllLines(Path.Combine(Root(), file)).Where(l => !l.TrimStart().StartsWith("//")));
        foreach (var word in new[] { "IsEscapeDown", "EscapeProbe", "kVK_Escape", "0x35", "Key.Escape" })
            Assert.False(code.Contains(word), $"{file} reads the Esc key again ({word}): Esc must not close a floating menu");
    }

    [Fact]
    public void The_English_words_and_the_manual_no_longer_say_Esc_closes_the_menu()
    {
        var en = File.ReadAllText(Path.Combine(Root(), "OpenTabletArtist/Assets/i18n/en.json"));
        Assert.DoesNotContain("press Esc", en);
        var manual = File.ReadAllText(Path.Combine(Root(), "OpenTabletArtist/Assets/manual/manual.md"));
        Assert.DoesNotContain("or press **Esc**", manual);
        Assert.DoesNotContain("**Esc** closes both", manual);
    }
}
