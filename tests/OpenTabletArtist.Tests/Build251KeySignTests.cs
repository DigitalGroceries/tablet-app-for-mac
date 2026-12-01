using System.Linq;
using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>#251 S6 (the test of V31 build 1): keys are shown by the sign printed on them, not by the program's
/// name for them ("⌘Equal", "RightBracket", "Section", "Plus", "ForwardSlash").</summary>
public class Build251KeySignTests
{
    [Theory]
    [InlineData("Equal", "=")]
    [InlineData("Minus", "-")]
    [InlineData("RightBracket", "]")]
    [InlineData("LeftBracket", "[")]
    [InlineData("Section", "§")]
    [InlineData("Plus", "+")]
    [InlineData("ForwardSlash", "/")]
    [InlineData("Backslash", "\\")]
    [InlineData("Clear", "⌧")]
    [InlineData("D7", "7")]
    [InlineData("Home", "Home")]
    public void KeyDisplayName_ShowsTheSignOnTheKey(string value, string shown) =>
        Assert.Equal(shown, AuxKeyBinding.KeyDisplayName(value));

    [Theory]
    [InlineData("Equal", "=")]
    [InlineData("RightBracket", "]")]
    [InlineData("Section", "§")]
    public void Describe_AKeystroke_EndsWithTheSign_NotTheProgramName(string key, string sign)
    {
        var text = AuxKeyBinding.Describe(new AuxBinding(AuxKind.Keyboard, new AuxCombo(true, false, false, key),
            AuxKeyBinding.None, AuxKeyBinding.None));
        Assert.EndsWith(sign, text);
        Assert.DoesNotContain(key, text);
    }

    /// <summary>#251 S10: the Change window had two "Clear"s: the keypad key under More keys and the button that
    /// removes the action. The key now shows Apple's sign for it.</summary>
    [Fact]
    public void TheKeypadClearKey_IsNotASecondClear()
    {
        Assert.DoesNotContain(AuxKeyBinding.Options, o => o.Display == "Clear");
        Assert.Equal("⌧", AuxKeyBinding.KeyDisplayName("Clear"));
    }

    [Fact]
    public void ThePickersOwnList_HasNoProgramNamesForPunctuation()
    {
        var shown = AuxKeyBinding.Options.Select(o => o.Display).ToList();
        foreach (var name in new[] { "Equal", "Minus", "RightBracket", "LeftBracket", "Section", "Plus", "ForwardSlash" })
            Assert.DoesNotContain(name, shown);
        // The stored values stay OTD's names, so saved settings keep working.
        var equal = AuxKeyBinding.Options.FirstOrDefault(o => o.Display == "=");
        if (equal != null) Assert.Equal("Equal", equal.Value);
    }
}
