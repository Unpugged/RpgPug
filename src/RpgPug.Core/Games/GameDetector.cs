using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RpgPug.Core.Archives;
using RpgPug.Core.Text;

namespace RpgPug.Core.Games;

/// <summary>
/// Identifies which RPG Maker produced a folder by the files each engine always ships,
/// and collects what the injector needs: title, an icon source and title-screen images.
/// </summary>
public static class GameDetector
{
    private static readonly string[] ImageExtensions = [".png", ".bmp", ".xyz", ".jpg", ".jpeg"];

    /// <param name="path">A game folder, a file inside it (e.g. RPG_RT.exe), or a folder that wraps the game folder.</param>
    public static GameInfo Detect(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("No path given.", nameof(path));

        string full = Path.GetFullPath(path.Trim().Trim('"'));
        string root = File.Exists(full) ? Path.GetDirectoryName(full)! : full;
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Folder not found: {root}");

        var info = TryDetect(root);
        if (info.Engine != EngineKind.Unknown) return info;

        // Archives often extract to "Download/GameName/..."; look one level down.
        foreach (var sub in Directory.EnumerateDirectories(root))
        {
            var inner = TryDetect(sub);
            if (inner.Engine != EngineKind.Unknown) return inner;
        }
        return info;
    }

    private static GameInfo TryDetect(string root)
    {
        if (FileExists(root, "RPG_RT.ldb") && FileExists(root, "RPG_RT.lmt"))
            return Detect2k(root);

        // Check the newer RGSS formats first: ".rvdata" must not match VX Ace's ".rvdata2".
        if (FileExists(root, "Game.rgss3a") || DirHasExtension(root, "Data", ".rvdata2"))
            return DetectRgss(root, EngineKind.VxAce, "Game.rgss3a");
        if (FileExists(root, "Game.rgss2a") || DirHasExtension(root, "Data", ".rvdata"))
            return DetectRgss(root, EngineKind.Vx, "Game.rgss2a");
        if (FileExists(root, "Game.rgssad") || DirHasExtension(root, "Data", ".rxdata"))
            return DetectRgss(root, EngineKind.Xp, "Game.rgssad");

        if (FileExists(root, Path.Combine("www", "data", "System.json")))
            return DetectMvMz(root, Path.Combine(root, "www"), EngineKind.Mv);
        if (FileExists(root, Path.Combine("data", "System.json")))
        {
            var kind = FileExists(root, Path.Combine("js", "rmmz_core.js")) ? EngineKind.Mz : EngineKind.Mv;
            return DetectMvMz(root, root, kind);
        }

        return new GameInfo(root, EngineKind.Unknown, FolderTitle(root), FindExecutable(root), null, [],
            ["No RPG Maker game data found here. Pick the folder that contains RPG_RT.ldb / Game.exe."]);
    }

    // ---- RPG Maker 2000 / 2003 -------------------------------------------------------------

    private static GameInfo Detect2k(string root)
    {
        var notes = new List<string>();
        string ini = Path.Combine(root, "RPG_RT.ini");
        string title = IniFile.ReadValue(ini, "RPG_RT", "GameTitle") ?? FolderTitle(root);

        var titleImages = ImagesIn(Path.Combine(root, "Title"));
        if (titleImages.Count == 0)
            notes.Add("No image in the game's Title folder (it may come from the RTP). Pick a banner image manually.");

        if (IniFile.ReadValue(ini, "RPG_RT", "FullPackageFlag") != "1")
            notes.Add("This game may use RTP graphics/sounds. Set the RTP folder option to bundle them, " +
                      "or the 3DS will need the RTP installed on the SD card.");

        if (FileExists(root, "dynloader.dll") || Directory.Exists(Path.Combine(root, "DynPlugins")))
            notes.Add("Uses DynRPG plugins. EasyRPG doesn't run DynRPG plugins, so features they add will be missing.");

        if (Directory.EnumerateFiles(root, "*.dll").Any(f => Path.GetFileName(f).StartsWith("harmony", StringComparison.OrdinalIgnoreCase)))
            notes.Add("Contains a custom Harmony.dll (patched runtime). Features it adds may not work on EasyRPG.");

        var movieDir = Path.Combine(root, "Movie");
        if (Directory.Exists(movieDir) && Directory.EnumerateFiles(movieDir).Any())
            notes.Add("Has video files in Movie/. EasyRPG may not play these; the game continues without them.");

        return new GameInfo(root, EngineKind.Rpg2k, title, FindExecutable(root), null, titleImages, notes)
        {
            Performance = PerformanceCheck.Analyze(root),
        };
    }

    // ---- RPG Maker XP / VX / VX Ace ------------------------------------------------------

    private static GameInfo DetectRgss(string root, EngineKind kind, string archiveName)
    {
        var notes = new List<string> { kind.SupportSummary() };
        string title = IniFile.ReadValue(Path.Combine(root, "Game.ini"), "Game", "Title") ?? FolderTitle(root);

        var titleImages = kind switch
        {
            EngineKind.Xp => ImagesIn(Path.Combine(root, "Graphics", "Titles")),
            EngineKind.Vx => ImagesIn(Path.Combine(root, "Graphics", "System"))
                .Where(p => Path.GetFileName(p).StartsWith("Title", StringComparison.OrdinalIgnoreCase)).ToList(),
            _ => ImagesIn(Path.Combine(root, "Graphics", "Titles1")),
        };

        if (FileExists(root, archiveName))
        {
            if (kind != EngineKind.VxAce)
                notes.Add($"Game data is packed in {archiveName}; it would need extracting before conversion.");
            else if (titleImages.Count == 0)
                titleImages = TitleImagesInArchive(Path.Combine(root, archiveName), notes);
        }

        return new GameInfo(root, kind, title, FindExecutable(root), null, titleImages, notes);
    }

    /// <summary>Copies the title screens out of a packed VX Ace game to a temp folder, so the banner can use them.</summary>
    private static List<string> TitleImagesInArchive(string archivePath, List<string> notes)
    {
        try
        {
            string id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                $"{archivePath}|{File.GetLastWriteTimeUtc(archivePath).Ticks}")))[..16];
            string dir = Path.Combine(Path.GetTempPath(), "RpgPug", "titles", id);
            Directory.CreateDirectory(dir);
            using var archive = Rgss3aArchive.Open(archivePath);
            foreach (var entry in archive.Entries.Where(e => e.Name.StartsWith("Graphics/Titles1/", StringComparison.OrdinalIgnoreCase)))
            {
                string file = Path.Combine(dir, Path.GetFileName(entry.Name));
                if (!File.Exists(file)) File.WriteAllBytes(file, archive.Read(entry));
            }
            return ImagesIn(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            notes.Add($"Couldn't read {Path.GetFileName(archivePath)}: {ex.Message}");
            return [];
        }
    }

    // ---- RPG Maker MV / MZ ------------------------------------------------------------------

    private static GameInfo DetectMvMz(string root, string dataRoot, EngineKind kind)
    {
        var notes = new List<string> { kind.SupportSummary() };
        var (gameTitle, title1Name, encrypted) = ReadMvSystem(Path.Combine(dataRoot, "data", "System.json"));

        var titleImages = new List<string>();
        if (!string.IsNullOrEmpty(title1Name))
        {
            string png = Path.Combine(dataRoot, "img", "titles1", title1Name + ".png");
            if (File.Exists(png)) titleImages.Add(png);
        }
        if (encrypted) notes.Add("Images are encrypted (.rpgmvp/.png_); title screen can't be used as banner directly.");

        string icon = Path.Combine(dataRoot, "icon", "icon.png");
        return new GameInfo(root, kind, gameTitle ?? FolderTitle(root), FindExecutable(root),
            File.Exists(icon) ? icon : null, titleImages, notes);
    }

    private static (string? Title, string? Title1Name, bool EncryptedImages) ReadMvSystem(string systemJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(systemJson));
            var r = doc.RootElement;
            // Blank strings count as missing, so an empty gameTitle falls back to the folder name.
            string? Str(string name) =>
                r.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString())
                    ? e.GetString()!.Trim()
                    : null;
            bool enc = r.TryGetProperty("hasEncryptedImages", out var h) && h.ValueKind == JsonValueKind.True;
            return (Str("gameTitle"), Str("title1Name"), enc);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return (null, null, false);
        }
    }

    // ---- helpers ----------------------------------------------------------------------------

    private static bool FileExists(string root, string relative) => File.Exists(Path.Combine(root, relative));

    private static bool DirHasExtension(string root, string dir, string ext)
    {
        var full = Path.Combine(root, dir);
        return Directory.Exists(full) && Directory.EnumerateFiles(full)
            .Any(f => Path.GetExtension(f).Equals(ext, StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> ImagesIn(string dir)
    {
        if (!Directory.Exists(dir)) return [];
        return Directory.EnumerateFiles(dir)
            .Where(f => ImageExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? FindExecutable(string root)
    {
        foreach (var name in new[] { "RPG_RT.exe", "Game.exe" })
        {
            var p = Path.Combine(root, name);
            if (File.Exists(p)) return p;
        }
        return Directory.EnumerateFiles(root, "*.exe")
            .Where(f =>
            {
                var n = Path.GetFileNameWithoutExtension(f);
                return !n.StartsWith("unins", StringComparison.OrdinalIgnoreCase)
                    && !n.Contains("config", StringComparison.OrdinalIgnoreCase)
                    && !n.Contains("setup", StringComparison.OrdinalIgnoreCase);
            })
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private static string FolderTitle(string root) =>
        Path.GetFileName(Path.TrimEndingDirectorySeparator(root)) is { Length: > 0 } name ? name : "RPG Maker Game";
}
