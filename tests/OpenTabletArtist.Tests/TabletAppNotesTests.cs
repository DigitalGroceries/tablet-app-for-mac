using System.Linq;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V32 (TASKS #265, Digital Groceries 1 Dec 2026: "Well thats the real BUG"): Forget / Reset also removes the app's own
/// notes for that tablet - its button order, the "Set up your buttons?" mark, ring modes, keys turned Off, display choices -
/// and nothing of any other tablet.</summary>
[Collection("AppSettings")]
public class TabletAppNotesTests
{
    [Theory]
    [InlineData("KeyOrder:Wacom PTK-440", true)]
    [InlineData("KeyMapOffered:Wacom PTK-440", true)]
    [InlineData("RingModes:Wacom PTK-440:0", true)]
    [InlineData("RingModes:Wacom PTK-440:0:app:com.adobe.Photoshop", true)]
    [InlineData("AuxKeyOff:Wacom PTK-440:pen:123", true)]
    [InlineData("KeyOrder:Wacom PTK-4400", false)]
    [InlineData("KeyOrder:Wacom PTK-44", false)]
    [InlineData("Theme", false)]
    [InlineData("Lightness:Wacom", false)]
    public void A_note_belongs_to_a_tablet_only_by_its_whole_name(string key, bool forIt)
        => Assert.Equal(forIt, TabletAppNotes.IsNoteFor(key, "Wacom PTK-440"));

    [Fact]
    public void Forget_removes_that_tablets_notes_and_keeps_the_rest()
    {
        const string t = "Wacom TEST-265", other = "Wacom TEST-2650";
        string[] mine = { $"KeyOrder:{t}", $"KeyMapOffered:{t}", $"RingModes:{t}:0", $"AuxEnabled:{t}" };
        string[] theirs = { $"KeyOrder:{other}", $"KeyMapOffered:{other}" };
        try
        {
            foreach (var k in mine.Concat(theirs)) AppSettings.Set(k, "x");
            var removed = TabletAppNotes.Forget(t);
            Assert.Equal(mine.OrderBy(k => k), removed.OrderBy(k => k));
            Assert.All(mine, k => Assert.Null(AppSettings.Get(k)));
            Assert.All(theirs, k => Assert.Equal("x", AppSettings.Get(k)));
        }
        finally { foreach (var k in mine.Concat(theirs)) AppSettings.Remove(k); }
    }
}
