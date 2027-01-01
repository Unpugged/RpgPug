using RpgPug.Core.Archives;

namespace RpgPug.Core.Build;

public sealed record RomFsStats(int GameFiles, int RtpFiles, long TotalBytes);

/// <summary>Copies the game (plus optional RTP) into the folder makerom packs as RomFS.</summary>
public static class RomFsStager
{
    // EasyRPG never runs the Windows binaries; leaving them out saves space.
    private static readonly HashSet<string> WindowsBinaryExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".lnk", ".url", ".pdb", ".bat", ".cmd" };

    private static readonly HashSet<string> JunkFiles =
        new(StringComparer.OrdinalIgnoreCase) { "Thumbs.db", "desktop.ini", ".DS_Store" };

    // Folders no game reads: macOS archive leftovers.
    private static readonly HashSet<string> JunkFolders = new(StringComparer.OrdinalIgnoreCase) { "__MACOSX" };

    public static RomFsStats Stage(string gameRoot, string destination, bool excludeWindowsBinaries, string? rtpPath,
        Action<string> log, CancellationToken ct, bool lowercaseNames = false, string? archiveName = null,
        IReadOnlyCollection<string>? skipFolders = null, bool includeSaves = false)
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
            if (archiveName is not null && relative.Equals(archiveName, StringComparison.OrdinalIgnoreCase)) continue;
            var parts = relative.Split(Path.DirectorySeparatorChar);
            if (parts.Take(parts.Length - 1).Any(JunkFolders.Contains)) continue;
            if (skipFolders is not null && parts.Length > 1 &&
                skipFolders.Contains(parts[0], StringComparer.OrdinalIgnoreCase) &&
                !(includeSaves && SaveData.IsSaveFile(name))) continue;

            // Saves live on the SD card, and a shared CIA shouldn't carry yours: PC saves are left out unless asked for.
            // Some games keep them in their own folder (Saves/, UserData/); it stays, empty, for games that list it.
            if (SaveData.IsSaveFile(name))
            {
                var folder = Path.GetDirectoryName(relative)!;
                Directory.CreateDirectory(Path.Combine(destination, lowercaseNames ? AsciiLower(folder) : folder));
                saveFiles++;
                if (!includeSaves) continue;
            }

            var target = Path.Combine(destination, lowercaseNames ? AsciiLower(relative) : relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
            gameFiles++;
            bytes += new FileInfo(file).Length;
        }
        log($"Copied {gameFiles} game files." + (saveFiles > 0 && !includeSaves ? $" Left out {saveFiles} PC save files (saves live on the SD card)." : ""));

        if (archiveName is not null && File.Exists(Path.Combine(gameRoot, archiveName)))
        {
            var (files, size) = Unpack(Path.Combine(gameRoot, archiveName), destination, lowercaseNames, ct);
            log($"Unpacked {files} files from {archiveName}.");
            gameFiles += files;
            bytes += size;
        }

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

    /// <summary>
    /// Unpacks a VX Ace archive over the loose files: when a file is in both, RGSS uses the archive's.
    /// </summary>
    private static (int Files, long Bytes) Unpack(string archivePath, string destination, bool lowercaseNames, CancellationToken ct)
    {
        using var archive = Rgss3aArchive.Open(archivePath);
        string root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        int files = 0;
        long bytes = 0;
        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            var target = Path.GetFullPath(Path.Combine(root, lowercaseNames ? AsciiLower(entry.Name) : entry.Name));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"The archive has a file outside the game folder: {entry.Name}");

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, archive.Read(entry));
            files++;
            bytes += entry.Size;
        }
        return (files, bytes);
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
