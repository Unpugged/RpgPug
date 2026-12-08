using RpgCiaBuilder.Core.Imaging;

namespace RpgCiaBuilder.Core.Games;

/// <summary>What might make a game struggle on original 3DS models (268 MHz CPU, 64MB for apps).</summary>
/// <param name="Concerns">Human-readable reasons; empty means nothing stood out.</param>
/// <param name="MemoryHeavy">True when a "Big game" memory preset is worth suggesting.</param>
public sealed record PerformanceReport(IReadOnlyList<string> Concerns, bool MemoryHeavy)
{
    public bool HasConcerns => Concerns.Count > 0;
}

/// <summary>
/// Heuristic scan of a 2000/2003 game's assets. New 3DS models have 3× the CPU and twice the memory, so
/// these concerns are about original models only. The thresholds are rough rules of thumb, not measurements.
/// </summary>
public static class PerformanceCheck
{
    private const long LargeGameBytes = 300L << 20;          // slow RomFS loads, big install
    private const long PictureMemoryBudget = 40L << 20;      // decoded Picture/ assets vs a 64MB app budget

    private static readonly HashSet<string> CompressedAudio =
        new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".ogg", ".oga", ".opus", ".wma" };

    private static readonly HashSet<string> ImageExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".png", ".bmp", ".xyz" };

    public static PerformanceReport Analyze(string root)
    {
        long totalBytes = 0, pictureMemory = 0;
        int compressedMusic = 0;

        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", options))
        {
            totalBytes += file.Length;
            string folder = TopFolder(root, file.FullName);

            if (folder.Equals("Music", StringComparison.OrdinalIgnoreCase) && CompressedAudio.Contains(file.Extension))
            {
                compressedMusic++;
            }
            else if (folder.Equals("Picture", StringComparison.OrdinalIgnoreCase) && ImageExtensions.Contains(file.Extension)
                     && ImageInfo.TryReadSize(file.FullName, out int w, out int h))
            {
                pictureMemory += (long)w * h * 4;
            }
        }

        var concerns = new List<string>();
        if (compressedMusic > 0)
            concerns.Add($"{compressedMusic} music track{(compressedMusic == 1 ? " is" : "s are")} MP3/OGG. " +
                         "Decoding takes a lot of CPU on original models and can cause slowdown (MIDI and WAV are lighter).");

        bool memoryHeavy = pictureMemory > PictureMemoryBudget;
        if (memoryHeavy)
            concerns.Add($"Its pictures need about {pictureMemory >> 20} MB once decoded. " +
                         "Scenes that show many at once may run out of memory on original models.");

        if (totalBytes > LargeGameBytes)
            concerns.Add($"The game is {totalBytes >> 20} MB, so loading may be slow.");

        return new PerformanceReport(concerns, memoryHeavy);
    }

    private static string TopFolder(string root, string file)
    {
        var relative = Path.GetRelativePath(root, file);
        int sep = relative.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
        return sep < 0 ? "" : relative[..sep];
    }
}
