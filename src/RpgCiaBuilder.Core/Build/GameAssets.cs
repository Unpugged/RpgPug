using RpgCiaBuilder.Core.Games;
using RpgCiaBuilder.Core.Imaging;

namespace RpgCiaBuilder.Core.Build;

/// <summary>Auto-detection of the icon and banner images for a game.</summary>
public static class GameAssets
{
    public static (PixelImage? Image, string Description) LoadDefaultIcon(GameInfo game)
    {
        if (game.IconImagePath is { } iconPath && ImageLoader.TryLoad(iconPath, out var icon, out _))
            return (icon, $"Auto: {Relative(game, iconPath)}");

        if (game.ExecutablePath is { } exe)
        {
            var exeIcon = ExeIconExtractor.Extract(exe);
            if (exeIcon is not null)
                return (exeIcon, $"Auto: icon of {Path.GetFileName(exe)}");
        }
        return (null, "No icon found, using a placeholder");
    }

    public static (PixelImage? Image, string Description) LoadDefaultBanner(GameInfo game)
    {
        foreach (var candidate in game.TitleImageCandidates)
        {
            if (ImageLoader.TryLoad(candidate, out var image, out _))
                return (image, $"Auto: {Relative(game, candidate)}");
        }
        return (null, "No title screen found, using a placeholder");
    }

    public static PixelImage PlaceholderIcon() =>
        PixelImage.Gradient(48, 48, new Rgb(0x5B, 0x6C, 0xF0), new Rgb(0x2B, 0x2F, 0x7A));

    public static PixelImage PlaceholderBanner() =>
        PixelImage.Gradient(256, 128, new Rgb(0x3A, 0x47, 0xA8), new Rgb(0x10, 0x12, 0x2E));

    public static string Relative(GameInfo game, string path) => Path.GetRelativePath(game.RootPath, path);
}
