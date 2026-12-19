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
}

/// <summary>The screen boxes are app-wide; tests that restore factory settings clear them. This test runs with nothing beside it.</summary>
[CollectionDefinition("ScreenMasksAlone", DisableParallelization = true)]
public class ScreenMasksAloneCollection { }
