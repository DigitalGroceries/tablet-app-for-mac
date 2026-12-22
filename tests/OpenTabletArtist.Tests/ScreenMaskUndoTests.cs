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
