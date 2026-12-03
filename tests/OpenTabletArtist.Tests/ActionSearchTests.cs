using System.Linq;
using OpenTabletArtist.Domain;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 #293 (Digital Groceries 3 Dec 2026: "a search option in that menu that is smart enough to understand what action or tool
/// the user looks for"): the user's own words find the action, first in the list.</summary>
public class ActionSearchTests
{
    [Theory]
    [InlineData("com.adobe.Photoshop", "eyedropper", "Eyedropper Tool")]
    [InlineData("com.adobe.Photoshop", "colour picker", "Eyedropper Tool")]
    [InlineData("com.adobe.Photoshop", "pipette", "Eyedropper Tool")]
    [InlineData("com.adobe.Photoshop", "eyedroper", "Eyedropper Tool")]
    [InlineData("com.adobe.Photoshop", "make the brush bigger", "Increase Brush Size")]
    [InlineData("com.adobe.Photoshop", "smaller brush", "Decrease Brush Size")]
    [InlineData("com.adobe.Photoshop", "softer brush", "Decrease Brush Hardness")]
    [InlineData("com.adobe.Photoshop", "rubber", "Eraser Tool")]
    [InlineData("com.adobe.Photoshop", "undo", "Undo")]
    [InlineData("com.adobe.Photoshop", "lasso", "Lasso Tool")]
    [InlineData("com.adobe.Photoshop", "rotate the canvas", "Rotate View Tool")]
    [InlineData("com.adobe.Photoshop", "text", "Type Tool")]
    [InlineData("com.adobe.illustrator", "colour picker", "Eyedropper Tool")]
    [InlineData("com.adobe.illustrator", "mirror", "Reflect Tool")]
    [InlineData("com.apple.logic10", "start", "Play / Stop")]
    [InlineData("com.apple.logic10", "record", "Record")]
    public void Own_words_find_the_action_first(string app, string query, string expected)
    {
        var found = ActionSearch.Find(query, AppActions.For(app));
        Assert.NotEmpty(found);
        Assert.Equal(expected, found[0].Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("the")]
    [InlineData("zzzzqq")]
    public void Nothing_to_go_on_finds_nothing(string query)
    {
        Assert.Empty(ActionSearch.Find(query, AppActions.For("com.adobe.Photoshop")));
    }

    [Fact]
    public void No_list_finds_nothing_and_results_are_capped()
    {
        Assert.Empty(ActionSearch.Find("undo", null));
        Assert.True(ActionSearch.Find("tool", AppActions.For("com.adobe.Photoshop")).Count <= ActionSearch.MaxResults);
        Assert.True(ActionSearch.Find("t", AppActions.For("com.adobe.Photoshop")).Count <= ActionSearch.MaxResults);
    }

    [Fact]
    public void Every_list_finds_its_own_actions_by_name()
    {
        foreach (var list in AppActions.All)
            foreach (var a in list.All)
                Assert.Contains(a, ActionSearch.Find(a.Name, list));
    }

    [Fact]
    public void Distance_counts_letter_changes()
    {
        Assert.Equal(0, ActionSearch.Distance("brush", "brush"));
        Assert.Equal(1, ActionSearch.Distance("eyedroper", "eyedropper"));
        Assert.Equal(1, ActionSearch.Distance("lasoo", "lasso"));
        Assert.Equal(2, ActionSearch.Distance("brsuh", "brush"));
    }

    /// <summary>V33 (Digital Groceries 3 Dec 2026: "I cant find the eye dropper tool listed in the PS tools?"): every action named
    /// "... Tool" is under Tools, where a user looks for a tool.</summary>
    [Fact]
    public void Every_tool_is_under_Tools()
    {
        foreach (var list in AppActions.All)
            foreach (var (group, actions) in list.Groups)
                foreach (var a in actions.Where(a => a.Name.EndsWith(" Tool")))
                    Assert.True(group == "Tools", $"{list.App}: {a.Name} is under {group}");
    }
}
