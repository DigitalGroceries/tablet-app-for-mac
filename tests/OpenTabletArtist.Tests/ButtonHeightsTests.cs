using Avalonia.Controls;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Digital Groceries 19 Dec 2026: two push-button heights; slide switches and icon buttons keep their size.</summary>
public class ButtonHeightsTests
{
    [Fact] public void TextButton_GetsTheStandardHeight() => Assert.True(ButtonHeights.ShouldBeStandard(false, new string[0], null, "Save", double.NaN, 0));
    [Fact] public void ThemedTextButton_GetsIt() => Assert.True(ButtonHeights.ShouldBeStandard(false, new string[0], "other", "Options…", double.NaN, 0));
    [Fact] public void HomeLink_KeepsItsTallSize() => Assert.False(ButtonHeights.ShouldBeStandard(false, new[] { "homeLink" }, null, "Get help", double.NaN, 0));
    [Fact] public void PlusMinus_KeepsItsSize() => Assert.False(ButtonHeights.ShouldBeStandard(false, new[] { "wacomPlusMinus" }, null, "+", double.NaN, 0));
    [Fact] public void FixedSizeButton_KeepsItsSize() => Assert.False(ButtonHeights.ShouldBeStandard(false, new string[0], null, "A", 24, 0));
    [Fact] public void LinkStyle_KeepsItsSize() => Assert.False(ButtonHeights.ShouldBeStandard(false, new string[0], "LinkButton", "Dismiss", double.NaN, 0));
    [Fact] public void PlainRadio_IsNotAPushButton() => Assert.False(ButtonHeights.ShouldBeStandard(true, new string[0], null, "Keyboard", double.NaN, 0));
    [Fact] public void FeelChip_GetsIt() => Assert.True(ButtonHeights.ShouldBeStandard(true, new[] { "penEndChip" }, null, "Tip Feel", double.NaN, 0));
    [Fact] public void IconOnly_KeepsItsSize() => Assert.False(ButtonHeights.ShouldBeStandard(false, new string[0], null, new Viewbox(), double.NaN, 0));
    [Fact] public void AlreadyTallEnough_Untouched() => Assert.False(ButtonHeights.ShouldBeStandard(false, new string[0], null, "Save", double.NaN, 48));
}
