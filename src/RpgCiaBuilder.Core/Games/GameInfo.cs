namespace RpgCiaBuilder.Core.Games;

/// <summary>What <see cref="GameDetector"/> found out about a game folder.</summary>
/// <param name="RootPath">The folder that holds the game's data (the one that goes into RomFS).</param>
/// <param name="Engine">Detected engine.</param>
/// <param name="Title">Game title from the game's own config, or the folder name.</param>
/// <param name="ExecutablePath">The game's Windows exe, used as an icon source.</param>
/// <param name="IconImagePath">A dedicated icon image (MV/MZ ship icon/icon.png).</param>
/// <param name="TitleImageCandidates">Title-screen images that can serve as the banner, best first.</param>
/// <param name="Notes">Warnings and hints to show the user.</param>
public sealed record GameInfo(
    string RootPath,
    EngineKind Engine,
    string Title,
    string? ExecutablePath,
    string? IconImagePath,
    IReadOnlyList<string> TitleImageCandidates,
    IReadOnlyList<string> Notes)
{
    /// <summary>Original-3DS performance assessment; only computed for engines that can be converted.</summary>
    public PerformanceReport? Performance { get; init; }
}
