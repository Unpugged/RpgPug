using System.Text;
using System.Text.RegularExpressions;
using RpgPug.Core.Games;

namespace RpgPug.Core.Build;

/// <summary>
/// Where a converted game keeps its saves on the 3DS, and moving PC saves there.
///
/// The contract with runtimes: every CIA carries <c>romfs:/rpgcia.ini</c> with a <c>SavePath=sdmc:/…</c> line.
/// All bundled runtimes (EasyRPG Player, VxAce3DS and RpgMV3DS) save there, so all converted games keep their saves
/// under one folder regardless of engine. A stock EasyRPG build would ignore the file and fall back to
/// <c>sdmc:/easyrpg-player/&lt;title id&gt;</c>.
/// </summary>
public static partial class SaveData
{
    public const string DefaultSaveRoot = "sdmc:/rpgcia/saves";
    public const string ManifestFileName = "rpgcia.ini";
    private const string SdPrefix = "sdmc:/";

    /// <summary>Folder created next to the CIA when no SD card path is given.</summary>
    public const string LocalSdFolderName = "SD card";

    /// <summary>The full 64-bit title ID makerom assigns: application high word, unique ID in bits 8–27.</summary>
    public static ulong TitleId(uint uniqueId) => 0x0004000000000000UL | ((ulong)uniqueId << 8);

    public static string FormatTitleId(uint uniqueId) => TitleId(uniqueId).ToString("X16");

    /// <summary>The folder this game's saves live in on the 3DS.</summary>
    public static string SavePathOnSd(string saveRoot, uint uniqueId, bool runtimeHonoursManifest) =>
        runtimeHonoursManifest
            ? $"{NormalizeRoot(saveRoot)}/{FormatTitleId(uniqueId)}"
            : $"sdmc:/easyrpg-player/{FormatTitleId(uniqueId)}";

    /// <summary>Null if valid, else a message.</summary>
    public static string? ValidateSaveRoot(string? root)
    {
        if (string.IsNullOrWhiteSpace(root)) return "Save folder is empty.";
        var r = root.Trim();
        if (!r.StartsWith(SdPrefix, StringComparison.Ordinal)) return "Save folder must start with sdmc:/ (the SD card).";
        var rest = r[SdPrefix.Length..].TrimEnd('/');
        if (rest.Length == 0) return "Save folder can't be the SD card root.";
        if (!rest.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.'))
            return "Save folder may only contain ASCII letters, digits and / - _ . (no spaces).";
        if (rest.Split('/').Any(seg => seg.Length == 0 || seg.Trim('.').Length == 0))
            return "Save folder has an empty or '.'/'..' part.";
        if (r.Length > 200) return "Save folder path is too long.";
        return null;
    }

    public static string NormalizeRoot(string root) => root.Trim().TrimEnd('/');

    [GeneratedRegex(@"^Save\d{2}\.(lsd|rxdata|rvdata|rvdata2)$|^(file\d+|global)\.rpgsave$", RegexOptions.IgnoreCase)]
    private static partial Regex SaveFileRegex();

    /// <summary>PC saves: Save01.lsd (2000/2003), Save01.rxdata/.rvdata/.rvdata2 (XP/VX/VX Ace),
    /// file1.rpgsave and their list global.rpgsave (MV). MV's settings (config.rpgsave) aren't a save.</summary>
    public static bool IsSaveFile(string fileName) => SaveFileRegex().IsMatch(fileName);

    /// <summary>PC saves in the game folder or any folder in it (some VX Ace games use Saves/ or UserData/).</summary>
    public static IReadOnlyList<string> FindSaves(string gameRoot) =>
        Directory.Exists(gameRoot)
            ? new[] { "Save*", "*.rpgsave" }.SelectMany(p => Directory.EnumerateFiles(gameRoot, p, SubfolderSearch))
                .Where(f => IsSaveFile(Path.GetFileName(f)))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList()
            : [];

    /// <summary>How many games are saved: MV's list of saves doesn't count as one.</summary>
    public static int CountSaves(string gameRoot) =>
        FindSaves(gameRoot).Count(f => !Path.GetFileName(f).Equals("global.rpgsave", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Whether the engine's runtime loads saves packed in the CIA. VxAce3DS and RpgMV3DS do, and prefer the SD card's
    /// when both have one; EasyRPG Player only looks on the SD card.
    /// </summary>
    public static bool RuntimeReadsPackedSaves(EngineKind engine) => engine is EngineKind.VxAce or EngineKind.Mv;

    private static readonly EnumerationOptions SubfolderSearch = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive,
    };

    /// <summary>Maps "sdmc:/a/b" onto a folder that stands for the SD card root, e.g. "E:\" → "E:\a\b".</summary>
    public static string ToLocalPath(string sdPath, string sdCardRoot) =>
        Path.Combine(sdCardRoot, sdPath[SdPrefix.Length..].Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// Copies the game's PC saves into <paramref name="sdCardRoot"/> at the path the 3DS will look in.
    /// A save in a subfolder keeps that subfolder, which is where the runtime looks for it.
    /// Never overwrites: a save already on the card may hold progress made on the 3DS.
    /// </summary>
    public static SaveExportResult ExportSaves(string gameRoot, string sdSavePath, string sdCardRoot)
    {
        var saves = FindSaves(gameRoot);
        var saveRoot = CiaBuilder.MvWebRoot(gameRoot);   // an MV game's paths start at its www folder
        var target = ToLocalPath(sdSavePath, sdCardRoot);
        var copied = new List<string>();
        var skipped = new List<string>();
        if (saves.Count == 0) return new SaveExportResult(target, copied, skipped);

        Directory.CreateDirectory(target);
        foreach (var save in saves)
        {
            var name = Path.GetRelativePath(saveRoot, save);
            var dest = Path.Combine(target, name);
            if (File.Exists(dest))
            {
                skipped.Add(name);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(save, dest);
            copied.Add(name);
        }
        return new SaveExportResult(target, copied, skipped);
    }

    /// <summary>MD5 of a runtime ELF, short form: shows which runtime build a CIA carries.</summary>
    public static string RuntimeMd5(string elfPath)
    {
        using var f = File.OpenRead(elfPath);
        return Convert.ToHexString(System.Security.Cryptography.MD5.HashData(f)).ToLowerInvariant();
    }

    /// <summary>Writes romfs:/rpgcia.ini. Runtimes only read the SavePath line; the rest is for people.</summary>
    public static void WriteManifest(string romfsRoot, CiaProject project, string savePath, string? gameRoot = null,
        string? runtimeElf = null)
    {
        var sb = new StringBuilder()
            .AppendLine("; Written by RpgPug. Runtimes read SavePath to decide where saves go.")
            .AppendLine("[RpgCia]")
            .AppendLine("Version=1")
            .AppendLine($"TitleId={FormatTitleId(project.UniqueId)}")
            .AppendLine($"Title={project.ShortTitle.ReplaceLineEndings(" ")}")
            .AppendLine($"Engine={project.Game.Engine}")
            .AppendLine($"SavePath={savePath}");
        if (gameRoot is not null) sb.AppendLine($"GameRoot={gameRoot}");
        // Build identity: the runtime logs these first, so a log always says which CIA produced it.
        sb.AppendLine($"Build={project.EffectiveBuildLabel.ReplaceLineEndings(" ")}")
          .AppendLine($"Packaged={DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        if (runtimeElf is not null && File.Exists(runtimeElf)) sb.AppendLine($"RuntimeMd5={RuntimeMd5(runtimeElf)}");
        File.WriteAllText(Path.Combine(romfsRoot, ManifestFileName), sb.ToString(), new UTF8Encoding(false));
    }
}

public sealed record SaveExportResult(string TargetFolder, IReadOnlyList<string> Copied, IReadOnlyList<string> Skipped);

/// <summary>Checks whether a runtime ELF reads romfs:/rpgcia.ini (the bundled ones do; a stock EasyRPG build doesn't).</summary>
public static class RuntimeInspector
{
    /// <summary>A runtime that reads the manifest contains this path as a string.</summary>
    private static readonly byte[] Marker = Encoding.ASCII.GetBytes("romfs:/" + SaveData.ManifestFileName);

    private static readonly Dictionary<string, (DateTime Stamp, bool Result)> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static bool HonoursManifest(string? elfPath)
    {
        if (string.IsNullOrWhiteSpace(elfPath) || !File.Exists(elfPath)) return false;
        var stamp = File.GetLastWriteTimeUtc(elfPath);
        lock (Cache)
        {
            if (Cache.TryGetValue(elfPath, out var hit) && hit.Stamp == stamp) return hit.Result;
        }

        bool result;
        try { result = File.ReadAllBytes(elfPath).AsSpan().IndexOf(Marker) >= 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { result = false; }

        lock (Cache) Cache[elfPath] = (stamp, result);
        return result;
    }
}
