using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V33 (GitHub's Mac run of 8bcccaf, 4 Dec 2026): tests that switch the app's language for a moment change one shared
/// setting, and a test running beside them read Portuguese where it expected English ("approval" not found in "O macOS está
/// aguardando…"). They run in this collection, which never runs in parallel with anything else.</summary>
[CollectionDefinition(nameof(LanguageSwitchCollection), DisableParallelization = true)]
public sealed class LanguageSwitchCollection { }
