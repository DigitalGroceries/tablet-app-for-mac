using System.Linq;
using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 #303: a ring's two directions come from one pick: the action and its opposite in the application's own list.</summary>
public class ActionPairsTests
{
    [Theory]
    [InlineData("com.adobe.Photoshop", "Brush Size", "Increase Brush Size", "Decrease Brush Size")]
    [InlineData("com.adobe.Photoshop", "Brush Hardness", "Increase Brush Hardness", "Decrease Brush Hardness")]
    [InlineData("com.adobe.Photoshop", "Redo / Undo", "Redo", "Undo")]
    [InlineData("com.adobe.illustrator", "Zoom", "Zoom In", "Zoom Out")]
    [InlineData("com.adobe.illustrator", "Bring Forward / Send Backward", "Bring Forward", "Send Backward")]
    [InlineData("com.apple.logic10", "Marker", "Next Marker", "Previous Marker")]
    [InlineData("com.apple.logic10", "Track", "Next Track", "Previous Track")]
    [InlineData("com.apple.logic10", "Fast Forward / Fast Rewind", "Fast Forward", "Fast Rewind")]
    [InlineData("com.mcneel.rhinoceros.8", "Rotate View", "Rotate View Right", "Rotate View Left")]
    public void Pairs_AreFoundAndNamed(string app, string name, string cw, string ccw)
    {
        var p = ActionPairs.For(AppActions.For(app)).FirstOrDefault(x => x.Name == name);
        Assert.NotNull(p);
        Assert.Equal(cw, p!.Clockwise.Name);
        Assert.Equal(ccw, p.Anticlockwise.Name);
    }

    [Fact]
    public void Switches_AreNotPaired_AndEachActionIsInOnePairAtMost()
    {
        foreach (var list in AppActions.All)
        {
            var pairs = ActionPairs.For(list);
            Assert.DoesNotContain(pairs, p => p.Clockwise.Name.Contains("on/off") || p.Anticlockwise.Name.Contains("on/off"));
            var used = pairs.SelectMany(p => new[] { p.Clockwise, p.Anticlockwise }).ToList();
            Assert.Equal(used.Count, used.Distinct().Count());
            Assert.All(pairs, p => Assert.NotEqual(p.Clockwise.Combo, p.Anticlockwise.Combo));
        }
    }

    [Fact]
    public void ThePairList_IsSearchable_AndLeadsBackToThePair()
    {
        var ps = AppActions.For("com.adobe.Photoshop")!;
        var pairs = ActionPairs.AsList(ps);
        var found = ActionSearch.Find("bigger brush", pairs);
        Assert.NotEmpty(found);
        var pair = ActionPairs.FromEntry(ps, found[0]);
        Assert.Equal("Brush Size", pair!.Name);
    }
}
