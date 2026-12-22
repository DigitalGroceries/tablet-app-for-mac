using System.Threading.Tasks;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Digital Groceries 19 Dec 2026 (test build 3a5): Undo / Command+Z did not change the screen boxes.</summary>
[Collection("ScreenMasksAlone")]
public class ScreenMaskUndoTests
{
    [Fact]
    public void TestRuns_NeverWriteTheDriversFile() => Assert.True(ScreenMasks.IsTestRun());

    [Fact]
    public async Task Undo_PutsTheBoxesBack_AndRedoTakesThemAgain()
    {
        var (session, _, _) = await SettingsWorkspaceTests.ConnectedForOthers();
        using var lifetime = session;
        var workspace = new SettingsWorkspace(session.Settings!, false);
        ScreenMasks.SetRaw("");
        var before = ScreenMasks.Raw();
        ScreenMasks.Save(new[] { new ScreenMasks.Mask(0, 0, 500, 500) });
        workspace.RecordMaskEdit(before);
        var after = ScreenMasks.Raw();
        Assert.NotEqual("", after);
        Assert.True(workspace.CanUndo);

        await workspace.UndoAsync();
        Assert.Equal("", ScreenMasks.Raw());
        await workspace.RedoAsync();
        Assert.Equal(after, ScreenMasks.Raw());
        ScreenMasks.SetRaw("");
    }

    /// <summary>V36 item 38: a typed change to the chosen patch replaces just that patch (one Undo step); Remove takes it out and chooses nothing.</summary>
    [Fact]
    public void ChosenPatch_CanBeReplaced_AndRemoved()
    {
        ScreenMasks.SetRaw("");
        ScreenMasks.Save(new[] { new ScreenMasks.Mask(0, 0, 100, 100), new ScreenMasks.Mask(400, 300, 200, 150) });
        ScreenMasks.Chosen = 1;
        Assert.True(ScreenMasks.Replace(1, new ScreenMasks.Mask(10, 20, 30, 40)));
        Assert.Equal(new ScreenMasks.Mask(10, 20, 30, 40), ScreenMasks.Load()[1]);
        Assert.Equal(new ScreenMasks.Mask(0, 0, 100, 100), ScreenMasks.Load()[0]);
        Assert.False(ScreenMasks.Replace(5, new ScreenMasks.Mask(1, 1, 10, 10)));
        Assert.True(ScreenMasks.Remove(1));
        Assert.Single(ScreenMasks.Load());
        Assert.Equal(-1, ScreenMasks.Chosen);
        ScreenMasks.SetRaw("");
    }

    /// <summary>V36 item 38 (Grok Bot's review): a strip a few screen pixels thin is still drawn on the Mapping drawing, at least 3 px.</summary>
    [Fact]
    public void ThinStrip_IsStillDrawn()
    {
        var frame = new Avalonia.Rect(0, 0, 1728, 1117);
        var eff = new Avalonia.Rect(0, 0, 900, 580);   // about half size: an 8 px strip is about 4 px, a 2 px one about 1 px
        var r = OpenTabletArtist.Controls.ActiveAreaDiagram.PatchToScreen(new ScreenMasks.Mask(0, 0, 1728, 2), frame, eff);
        Assert.NotNull(r);
        Assert.True(r!.Value.Height >= 3, $"drawn height {r.Value.Height}");
    }

    /// <summary>Briel (PTH-460) 22 Dec 2026: "I found it hard to make them smaller". Every patch up to 64 x 64 was
    /// thrown away on loading, so a small patch vanished on the next redraw and was gone for the pen after a restart.</summary>
    [Fact]
    public void SmallPatches_SurviveLoading_OnlyTheOldDotsAreDropped()
    {
        ScreenMasks.SetRaw("");
        ScreenMasks.Save(new[]
        {
            new ScreenMasks.Mask(0, 0, 40, 30),      // a small hand-made patch
            new ScreenMasks.Mask(100, 0, 8, 8),      // the smallest allowed
            new ScreenMasks.Mask(200, 0, 1920, 8),   // a thin strip along the top
            new ScreenMasks.Mask(300, 300, 64, 64),  // an old 3a5 dot
        });
        var loaded = ScreenMasks.Load();
        Assert.Equal(3, loaded.Count);
        Assert.Contains(new ScreenMasks.Mask(0, 0, 40, 30), loaded);
        Assert.Contains(new ScreenMasks.Mask(100, 0, 8, 8), loaded);
        Assert.Contains(new ScreenMasks.Mask(200, 0, 1920, 8), loaded);
        Assert.DoesNotContain(new ScreenMasks.Mask(300, 300, 64, 64), loaded);
        ScreenMasks.SetRaw("");
    }
}

/// <summary>The screen boxes are app-wide; tests that restore factory settings clear them. This test runs with nothing beside it.</summary>
[CollectionDefinition("ScreenMasksAlone", DisableParallelization = true)]
public class ScreenMasksAloneCollection { }
