namespace RpgCiaBuilder.Core.Build;

public sealed record RomFsStats(int GameFiles, int RtpFiles, long TotalBytes);

/// <summary>Copies the game (plus optional RTP) into the folder makerom packs as RomFS.</summary>
public static class RomFsStager
{
    // EasyRPG never runs the Windows binaries; leaving them out saves space.
    private static readonly HashSet<string> WindowsBinaryExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".lnk", ".url", ".pdb" };

    private static readonly HashSet<string> JunkFiles =
        new(StringComparer.OrdinalIgnoreCase) { "Thumbs.db", "desktop.ini", ".DS_Store" };

    public static RomFsStats Stage(string gameRoot, string destination, bool excludeWindowsBinaries, string? rtpPath,
        Action<string> log, CancellationToken ct, bool lowercaseNames = false)
    {
        Directory.CreateDirectory(destination);
        int gameFiles = 0, rtpFiles = 0, saveFiles = 0;
        long bytes = 0;

        foreach (var file in Directory.EnumerateFiles(gameRoot, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            var name = Path.GetFileName(file);
            if (JunkFiles.Contains(name)) continue;
            if (excludeWindowsBinaries && WindowsBinaryExtensions.Contains(Path.GetExtension(file))) continue;

            var relative = Path.GetRelativePath(gameRoot, file);

            // RomFS is read-only and runtimes save to the SD card, so PC saves are useless here.
            if (!relative.Contains(Path.DirectorySeparatorChar) && SaveData.IsSaveFile(name))
            {
                saveFiles++;
                continue;
            }

            var target = Path.Combine(destination, lowercaseNames ? AsciiLower(relative) : relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
            gameFiles++;
            bytes += new FileInfo(file).Length;
        }
        log($"Copied {gameFiles} game files." + (saveFiles > 0 ? $" Left out {saveFiles} PC save files (saves live on the SD card)." : ""));

        if (!string.IsNullOrWhiteSpace(rtpPath))
        {
            // Only asset subfolders (CharSet/, Music/, …); skip the RTP's own root files (readme, exe, ini).
            foreach (var file in Directory.EnumerateFiles(rtpPath, "*", SearchOption.AllDirectories))
            {
                ct.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(rtpPath, file);
                if (!relative.Contains(Path.DirectorySeparatorChar)) continue;
                if (JunkFiles.Contains(Path.GetFileName(file))) continue;

                // The game's own files win over RTP files with the same name.
                var target = Path.Combine(destination, lowercaseNames ? AsciiLower(relative) : relative);
                if (File.Exists(target) || HasSameNameOtherExtension(target)) continue;

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
                rtpFiles++;
                bytes += new FileInfo(file).Length;
            }
            log($"Merged {rtpFiles} RTP files the game doesn't override.");
        }

        return new RomFsStats(gameFiles, rtpFiles, bytes);
    }

    /// <summary>Lowercases A-Z only: the VxAce3DS runtime folds romfs paths the same way, so lookups match.</summary>
    public static string AsciiLower(string s) =>
        string.Create(s.Length, s, (span, src) =>
        {
            for (int i = 0; i < src.Length; i++) span[i] = src[i] is >= 'A' and <= 'Z' ? (char)(src[i] + 32) : src[i];
        });

    /// <summary>RPG Maker references assets without extension, so Hero.png in the game overrides RTP Hero.xyz.</summary>
    private static bool HasSameNameOtherExtension(string target)
    {
        var dir = Path.GetDirectoryName(target)!;
        if (!Directory.Exists(dir)) return false;
        var stem = Path.GetFileNameWithoutExtension(target);
        return Directory.EnumerateFiles(dir, stem + ".*")
            .Any(f => Path.GetFileNameWithoutExtension(f).Equals(stem, StringComparison.OrdinalIgnoreCase));
    }
}
