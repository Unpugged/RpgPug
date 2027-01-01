using RpgPug.Core.Games;

namespace RpgPug.Core.Build;

/// <summary>Paths to the external programs the build needs. Null means "search for it".</summary>
public sealed class ToolPaths
{
    public string? MakeRom { get; set; }
    public string? BannerTool { get; set; }

    /// <summary>EasyRPG Player built for 3DS (RPG Maker 2000/2003 games), as an ELF. Ships in tools/.</summary>
    public string? RuntimeElf { get; set; }

    /// <summary>VxAce3DS runtime (RPG Maker VX Ace games), as an ELF. Ships in tools/.</summary>
    public string? VxAceElf { get; set; }

    /// <summary>RpgMV3DS runtime (RPG Maker MV games), as an ELF. Ships in tools/.</summary>
    public string? MvElf { get; set; }

    /// <summary>The runtime ELF a game of this engine runs on.</summary>
    public string? RuntimeElfFor(EngineKind engine) => engine switch
    {
        EngineKind.VxAce => VxAceElf,
        EngineKind.Mv => MvElf,
        _ => RuntimeElf,
    };

    public static string RuntimeName(EngineKind engine) => engine switch
    {
        EngineKind.VxAce => "VxAce3DS runtime",
        EngineKind.Mv => "RpgMV3DS runtime",
        _ => "EasyRPG Player",
    };

    /// <summary>Optional replacement for the built-in RSF template.</summary>
    public string? RsfTemplate { get; set; }

    /// <summary>Optional: ffmpeg.exe (with ffprobe.exe beside it), used to convert VX Ace movies.</summary>
    public string? Ffmpeg { get; set; }

    /// <summary>ffprobe.exe next to <see cref="Ffmpeg"/>, or null.</summary>
    public string? Ffprobe => Ffmpeg is null ? null
        : Path.Combine(Path.GetDirectoryName(Ffmpeg) ?? "", OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe") is var p && File.Exists(p) ? p : null;

    public ToolPaths Clone() => (ToolPaths)MemberwiseClone();

    /// <summary>Problems that stop a build. With an engine, only that engine's runtime is required.</summary>
    public IEnumerable<string> MissingToolErrors(EngineKind? engine = null)
    {
        if (!File.Exists(MakeRom)) yield return "makerom.exe not found. Put it in the tools folder or set its path.";
        if (!File.Exists(BannerTool)) yield return "bannertool.exe not found. Put it in the tools folder or set its path.";
        if (engine is null or EngineKind.Rpg2k && !File.Exists(RuntimeElf))
            yield return "easyrpg-player.elf not found. It ships in the tools folder; re-extract the download or set its path.";
        if (engine is null or EngineKind.VxAce && !File.Exists(VxAceElf))
            yield return "vxace3ds.elf not found. It ships in the tools folder; re-extract the download or set its path.";
        if (engine is null or EngineKind.Mv && !File.Exists(MvElf))
            yield return "rpgmv3ds.elf not found. It ships in the tools folder; re-extract the download or set its path.";
        if (!string.IsNullOrWhiteSpace(RsfTemplate) && !File.Exists(RsfTemplate)) yield return "Custom RSF template not found.";
    }
}

public static class ToolLocator
{
    /// <summary>Environment variable pointing at an extra tools folder.</summary>
    public const string ToolsEnvironmentVariable = "RPGCIA_TOOLS";

    /// <summary>
    /// Fills in each missing path by searching: $RPGCIA_TOOLS, a "tools" folder next to the
    /// program or in any parent folder (so dev builds under bin/ find the repo's tools/), then PATH.
    /// Configured paths that exist are kept as they are.
    /// </summary>
    public static ToolPaths Resolve(ToolPaths? configured)
    {
        var result = configured?.Clone() ?? new ToolPaths();
        var folders = SearchFolders().ToList();

        result.MakeRom = Keep(result.MakeRom) ?? FindFile(folders, "makerom.exe") ?? FindOnPath("makerom.exe");
        result.BannerTool = Keep(result.BannerTool) ?? FindFile(folders, "bannertool.exe") ?? FindOnPath("bannertool.exe");
        result.RuntimeElf = Keep(result.RuntimeElf) ?? FindFile(folders, "easyrpg-player.elf");
        result.VxAceElf = Keep(result.VxAceElf) ?? FindFile(folders, "vxace3ds.elf");
        result.MvElf = Keep(result.MvElf) ?? FindFile(folders, "rpgmv3ds.elf");
        result.RsfTemplate = Keep(result.RsfTemplate) ?? FindFile(folders, "template.rsf");
        result.Ffmpeg = Keep(result.Ffmpeg) ?? FindFile(folders, "ffmpeg.exe") ?? FindOnPath("ffmpeg.exe");
        return result;
    }

    public static IEnumerable<string> SearchFolders()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var env = Environment.GetEnvironmentVariable(ToolsEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env) && seen.Add(env)) yield return env;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int depth = 0; dir is not null && depth < 8; depth++, dir = dir.Parent)
        {
            var tools = Path.Combine(dir.FullName, "tools");
            if (Directory.Exists(tools) && seen.Add(tools)) yield return tools;
        }
    }

    private static string? Keep(string? path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;

    private static string? FindFile(IEnumerable<string> folders, string name) =>
        folders.Select(f => Path.Combine(f, name)).FirstOrDefault(File.Exists);

    private static string? FindOnPath(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(p =>
            {
                try { return Path.Combine(p.Trim(), name); }
                catch (ArgumentException) { return null; }
            })
            .FirstOrDefault(p => p is not null && File.Exists(p));
}
