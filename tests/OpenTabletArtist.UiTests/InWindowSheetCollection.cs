using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V36 item 44d (22 Dec 2026): xunit runs test classes side by side; the Avalonia window tests all share one UI thread, so an async sheet
/// test's waits let another class's sheet test run in between, and the two overwrote InWindowSheet's shared state (which window it uses, the open
/// sheets). About 1 full run in 3 failed 15 sheet tests at once. Every class that opens an in-window sheet is in this collection: they run one at a time.</summary>
[CollectionDefinition("InWindowSheet", DisableParallelization = true)]
public sealed class InWindowSheetCollection { }
