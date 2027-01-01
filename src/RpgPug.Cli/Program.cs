using RpgPug.Core.Build;
using RpgPug.Core.Games;
using RpgPug.Core.Imaging;

namespace RpgPug.Cli;

/// <summary>
/// Console front end. Everything is auto-detected; options only override.
///   rpgcia "C:\Games\MyGame"                 → build MyGame.cia next to the game folder
///   rpgcia "C:\Games\MyGame" --detect        → just show what was detected
///   rpgcia "C:\Games\MyGame" --export-assets out\  → write icon.png / banner.png previews
/// </summary>
internal static class Program
{
    private const string Usage = """
        Usage: rpgcia <game-folder> [options]

          --detect                 Show what was detected and exit
          --export-assets <dir>    Write the rendered icon.png / banner.png to <dir> and exit
          -o, --output <file.cia>  Output file (default: <title>.cia in the outputs folder)

        Home Menu
          --title <text>           Short title (max 64)
          --long-title <text>      Long title (max 128)
          --publisher <text>       Publisher (max 64)
          --id <hex>               Unique ID, 0x00300-0xF7FFF (default: derived from the title)
          --product-code <code>    e.g. CTR-P-ABCD

        Images and sound
          --icon <image|exe>       Icon source (default: game's icon)
          --banner <image>         Banner source (default: first title-screen image)
          --icon-fit fill|fit|stretch      (default fit)
          --banner-fit fill|fit|stretch    (default fill)
          --banner-motion still|sway|spin  Flat banner, or the picture on a moving 3D card (default still)
          --icon-bg <#RRGGBB>      Icon background colour (default #FFFFFF)
          --smooth                 Smooth scaling instead of pixel-art scaling
          --audio <file.wav>       Banner jingle, about 3 s (default: silence)

        Game data
          --rtp <folder>           Merge an RTP into the game so it runs standalone
          --keep-binaries          Keep .exe/.dll files in RomFS

        Target models (one CIA always runs on every model; this only picks memory sizes)
          --target all             All models: 64MB original / 124MB New (default)
          --target old-boost       Big game: 96MB on original 3DS (Home button may not work)
          --target new3ds          New 3DS only: really gets 124MB (won't start on original 3DS)
          --system-mode <64MB|72MB|80MB|96MB>    Original 3DS memory, overrides --target
          --system-mode-ext <Legacy|124MB>    New 3DS memory, overrides --target

        Saves (the 3DS keeps saves on the SD card; PC saves are left out of the CIA unless you ask)
          --save-root <sdmc:/...>  SD folder for converted games' saves (default sdmc:/rpgcia/saves)
          --sd <folder>            Your SD card's drive/folder for copying PC saves
                                   (default: an "SD card" folder next to the CIA)
          --no-saves               Don't copy the game's PC saves
          --include-saves          Put the PC saves in the CIA too (VX Ace and MV). Don't share such a CIA
          --copy-saves             Only copy the PC saves (no build), then exit

        Tools (default: searched in tools\ folders and PATH)
          --makerom <exe>  --bannertool <exe>  --rsf <template.rsf>
          --elf <easyrpg-player.elf>  --vxace-elf <vxace3ds.elf>  --mv-elf <rpgmv3ds.elf>   (all ship in tools\)
          --ffmpeg <exe>           ffmpeg for VX Ace movies (ffprobe must be beside it)
          --keep-work              Keep the temp work folder
          --label <text>           Build name logged on line 1 of the runtime's log (default: CIA file name)
        """;

    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args.Any(a => a is "-h" or "--help" or "/?"))
        {
            Console.WriteLine(Usage);
            return args.Length == 0 ? 1 : 0;
        }

        Options opts;
        try { opts = Options.Parse(args); }
        catch (ArgumentException ex)
        {
            WriteColor(ConsoleColor.Red, ex.Message);
            Console.WriteLine("Run with --help for usage.");
            return 2;
        }

        try
        {
            return await RunAsync(opts);
        }
        catch (BuildException ex)
        {
            WriteColor(ConsoleColor.Red, "Build failed:");
            WriteColor(ConsoleColor.Red, ex.Message);
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            WriteColor(ConsoleColor.Red, ex.Message);
            return 1;
        }
    }

    private static async Task<int> RunAsync(Options o)
    {
        var game = GameDetector.Detect(o.GamePath);
        PrintDetection(game);
        if (o.DetectOnly) return game.Engine == EngineKind.Unknown ? 1 : 0;

        var settings = AppSettings.Load();
        var configured = settings.Tools.Clone();
        configured.MakeRom = o.MakeRom ?? configured.MakeRom;
        configured.BannerTool = o.BannerTool ?? configured.BannerTool;
        configured.RuntimeElf = o.Elf ?? configured.RuntimeElf;
        configured.VxAceElf = o.VxAceElf ?? configured.VxAceElf;
        configured.MvElf = o.MvElf ?? configured.MvElf;
        configured.RsfTemplate = o.Rsf ?? configured.RsfTemplate;
        configured.Ffmpeg = o.Ffmpeg ?? configured.Ffmpeg;
        var tools = ToolLocator.Resolve(configured);

        var project = CiaProject.CreateDefault(game, settings.EffectiveOutputFolder);
        project.SaveRoot = string.IsNullOrWhiteSpace(settings.SaveRoot) ? SaveData.DefaultSaveRoot : settings.SaveRoot;
        project.SdCardPath = settings.SdCardPath;
        ApplyOverrides(project, o);

        string? runtimeElf = tools.RuntimeElfFor(game.Engine);
        bool customRuntime = File.Exists(runtimeElf) && !RuntimeInspector.HonoursManifest(runtimeElf);
        string savePath = SaveData.SavePathOnSd(project.SaveRoot, project.UniqueId, !customRuntime);
        int pcSaves = SaveData.CountSaves(game.RootPath);

        Console.WriteLine($"  Icon:    {project.IconSourceDescription}");
        Console.WriteLine($"  Banner:  {project.BannerSourceDescription}" +
            (project.BannerMotion == BannerMotion.Still ? "" : $"  ({project.BannerMotion.DisplayName()})"));
        Console.WriteLine($"  ID:      {TitleIds.Format(project.UniqueId)}  {project.ProductCode}  (title ID {SaveData.FormatTitleId(project.UniqueId)})");
        Console.WriteLine($"  Saves:   {savePath}" + (pcSaves > 0 ? $"  ({pcSaves} PC save(s) found)" : ""));
        if (customRuntime)
            WriteColor(ConsoleColor.Yellow, $"  ! {Path.GetFileName(runtimeElf)} isn't the bundled runtime and ignores the save folder setting. Drop the --elf option to use the bundled one.");
        Console.WriteLine();

        if (o.CopySavesOnly)
        {
            if (SaveData.ValidateSaveRoot(project.SaveRoot) is { } err) throw new ArgumentException(err);
            if (!string.IsNullOrWhiteSpace(project.SdCardPath) && !Directory.Exists(project.SdCardPath))
                throw new DirectoryNotFoundException($"SD card folder not found: {project.SdCardPath}");
            var export = SaveData.ExportSaves(game.RootPath, savePath, project.EffectiveSdCardPath);
            CiaBuilder.LogSaveExport(export, string.IsNullOrWhiteSpace(project.SdCardPath), (level, msg) => PrintLog(new BuildLog(level, msg)));
            return 0;
        }

        if (o.ExportAssetsDir is { } exportDir)
        {
            Directory.CreateDirectory(exportDir);
            project.RenderIcon().SavePng(Path.Combine(exportDir, "icon.png"));
            project.RenderBanner().SavePng(Path.Combine(exportDir, "banner.png"));
            WriteColor(ConsoleColor.Green, $"Wrote icon.png and banner.png to {Path.GetFullPath(exportDir)}");
            return 0;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        var progress = new SyncProgress<BuildLog>(PrintLog);
        try
        {
            await new CiaBuilder(tools).BuildAsync(project, progress, cts.Token);
            return 0;
        }
        catch (OperationCanceledException)
        {
            WriteColor(ConsoleColor.Yellow, "Cancelled.");
            return 130;
        }
    }

    private static void ApplyOverrides(CiaProject p, Options o)
    {
        if (o.Title is { } t) { p.ShortTitle = t; p.LongTitle = o.LongTitle ?? t; }
        if (o.LongTitle is { } lt) p.LongTitle = lt;
        if (o.Publisher is { } pub) p.Publisher = pub;
        if (o.Title is not null && o.Id is null) p.UniqueId = TitleIds.FromTitle(o.Title);
        if (o.Id is { } id) p.UniqueId = id;
        if (o.ProductCode is { } pc) p.ProductCode = pc;
        if (o.Output is { } output) p.OutputPath = Path.GetFullPath(output);
        if (o.Label is { } label) p.BuildLabel = label;

        if (o.Icon is { } icon)
        {
            p.IconSource = ImageLoader.Load(icon);
            p.IconSourceDescription = Path.GetFileName(icon);
        }
        if (o.Banner is { } banner)
        {
            p.BannerSource = ImageLoader.Load(banner);
            p.BannerSourceDescription = Path.GetFileName(banner);
        }
        if (o.IconFit is { } iconFit) p.IconFit = iconFit;
        if (o.BannerFit is { } bannerFit) p.BannerFit = bannerFit;
        if (o.BannerMotion is { } motion) p.BannerMotion = motion;
        if (o.IconBackground is { } bg) p.IconBackground = bg;
        if (o.Smooth) p.PixelArtScaling = false;
        p.BannerAudioPath = o.Audio;

        p.RtpPath = o.Rtp;
        p.ExcludeWindowsBinaries = !o.KeepBinaries;
        if (o.Target is { } target)
        {
            p.SystemMode = target.SystemMode;
            p.SystemModeExt = target.SystemModeExt;
            p.NewOnly = target.NewOnly;
        }
        if (o.SystemMode is { } sm) p.SystemMode = sm;
        if (o.SystemModeExt is { } sme) p.SystemModeExt = sme;
        p.KeepWorkFolder = o.KeepWork;

        if (o.SaveRoot is { } saveRoot) p.SaveRoot = saveRoot;
        if (o.SdCard is { } sd) p.SdCardPath = sd;
        if (o.NoSaves) p.ExportPcSaves = false;
        p.IncludePcSaves = o.IncludeSaves;
    }

    private static void PrintDetection(GameInfo game)
    {
        Console.WriteLine();
        Console.WriteLine($"  Folder:  {game.RootPath}");
        Console.Write("  Engine:  ");
        WriteColor(game.Engine.IsSupported() ? ConsoleColor.Green : ConsoleColor.Red, game.Engine.DisplayName());
        Console.WriteLine($"  Title:   {game.Title}");
        if (game.ExecutablePath is { } exe) Console.WriteLine($"  Exe:     {Path.GetFileName(exe)}");
        foreach (var img in game.TitleImageCandidates)
            Console.WriteLine($"  Title image: {Path.GetRelativePath(game.RootPath, img)}");
        foreach (var note in game.Notes)
            WriteColor(ConsoleColor.Yellow, $"  ! {note}");

        if (game.Performance is { } perf)
        {
            Console.Write("  3DS / 3DS XL / 2DS:  ");
            if (!perf.HasConcerns)
            {
                WriteColor(ConsoleColor.Green, "should run fine");
            }
            else
            {
                WriteColor(ConsoleColor.Yellow, "may run slowly or run out of memory");
                foreach (var concern in perf.Concerns) WriteColor(ConsoleColor.Yellow, $"    - {concern}");
                if (perf.MemoryHeavy)
                    WriteColor(ConsoleColor.Yellow, "    Tip: if it crashes in picture-heavy scenes, rebuild with --target old-boost.");
            }
            Console.Write("  New 3DS / New XL / New 2DS XL:  ");
            WriteColor(ConsoleColor.Green, "full speed (804 MHz + L2 cache enabled)");
        }
    }

    private static void PrintLog(BuildLog entry)
    {
        var color = entry.Level switch
        {
            BuildLogLevel.Tool => ConsoleColor.DarkGray,
            BuildLogLevel.Warning => ConsoleColor.Yellow,
            BuildLogLevel.Error => ConsoleColor.Red,
            BuildLogLevel.Success => ConsoleColor.Green,
            _ => Console.ForegroundColor,
        };
        WriteColor(color, entry.Message);
    }

    private static readonly object ConsoleLock = new();

    private static void WriteColor(ConsoleColor color, string text)
    {
        lock (ConsoleLock)
        {
            var previous = Console.ForegroundColor;
            Console.ForegroundColor = color;
            Console.WriteLine(text);
            Console.ForegroundColor = previous;
        }
    }

    /// <summary>IProgress that reports immediately (Progress&lt;T&gt; would post to the thread pool and reorder lines).</summary>
    private sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}

internal sealed class Options
{
    public string GamePath { get; private set; } = "";
    public bool DetectOnly { get; private set; }
    public string? ExportAssetsDir { get; private set; }
    public string? Output { get; private set; }
    public string? Label { get; private set; }
    public string? Title { get; private set; }
    public string? LongTitle { get; private set; }
    public string? Publisher { get; private set; }
    public uint? Id { get; private set; }
    public string? ProductCode { get; private set; }
    public string? Icon { get; private set; }
    public string? Banner { get; private set; }
    public FitMode? IconFit { get; private set; }
    public FitMode? BannerFit { get; private set; }
    public BannerMotion? BannerMotion { get; private set; }
    public Rgb? IconBackground { get; private set; }
    public bool Smooth { get; private set; }
    public string? Audio { get; private set; }
    public string? Rtp { get; private set; }
    public bool KeepBinaries { get; private set; }
    public TargetPreset? Target { get; private set; }
    public string? SystemMode { get; private set; }
    public string? SystemModeExt { get; private set; }
    public string? MakeRom { get; private set; }
    public string? BannerTool { get; private set; }
    public string? Elf { get; private set; }
    public string? VxAceElf { get; private set; }
    public string? MvElf { get; private set; }
    public string? Rsf { get; private set; }
    public string? Ffmpeg { get; private set; }
    public bool KeepWork { get; private set; }
    public string? SaveRoot { get; private set; }
    public string? SdCard { get; private set; }
    public bool NoSaves { get; private set; }
    public bool IncludeSaves { get; private set; }
    public bool CopySavesOnly { get; private set; }

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{a} needs a value.");

            switch (a)
            {
                case "--detect": o.DetectOnly = true; break;
                case "--export-assets": o.ExportAssetsDir = Next(); break;
                case "-o" or "--output": o.Output = Next(); break;
                case "--label": o.Label = Next(); break;
                case "--title": o.Title = Next(); break;
                case "--long-title": o.LongTitle = Next(); break;
                case "--publisher": o.Publisher = Next(); break;
                case "--id":
                    o.Id = TitleIds.TryParse(Next(), out var id) ? id : throw new ArgumentException("--id must be hex, e.g. 0xC1234.");
                    break;
                case "--product-code": o.ProductCode = Next(); break;
                case "--icon": o.Icon = Next(); break;
                case "--banner": o.Banner = Next(); break;
                case "--icon-fit": o.IconFit = ParseFit(Next()); break;
                case "--banner-fit": o.BannerFit = ParseFit(Next()); break;
                case "--banner-motion":
                    var motionName = Next();
                    o.BannerMotion = Enum.TryParse<BannerMotion>(motionName, ignoreCase: true, out var m) && Enum.IsDefined(m)
                        ? m : throw new ArgumentException($"--banner-motion must be still, sway or spin (got '{motionName}').");
                    break;
                case "--icon-bg":
                    o.IconBackground = Rgb.TryParse(Next(), out var c) ? c : throw new ArgumentException("--icon-bg must be #RRGGBB.");
                    break;
                case "--smooth": o.Smooth = true; break;
                case "--audio": o.Audio = Next(); break;
                case "--rtp": o.Rtp = Next(); break;
                case "--keep-binaries": o.KeepBinaries = true; break;
                case "--target":
                    var targetId = Next();
                    o.Target = TargetPreset.FromId(targetId)
                        ?? throw new ArgumentException($"--target must be all, old-boost or new3ds (got '{targetId}').");
                    break;
                case "--system-mode": o.SystemMode = Next(); break;
                case "--system-mode-ext": o.SystemModeExt = Next(); break;
                case "--makerom": o.MakeRom = Next(); break;
                case "--bannertool": o.BannerTool = Next(); break;
                case "--elf": o.Elf = Next(); break;
                case "--vxace-elf": o.VxAceElf = Next(); break;
                case "--mv-elf": o.MvElf = Next(); break;
                case "--rsf": o.Rsf = Next(); break;
                case "--ffmpeg": o.Ffmpeg = Next(); break;
                case "--keep-work": o.KeepWork = true; break;
                case "--save-root": o.SaveRoot = Next(); break;
                case "--sd": o.SdCard = Next(); break;
                case "--no-saves": o.NoSaves = true; break;
                case "--include-saves": o.IncludeSaves = true; break;
                case "--copy-saves": o.CopySavesOnly = true; break;
                default:
                    if (a.StartsWith('-')) throw new ArgumentException($"Unknown option {a}.");
                    if (o.GamePath.Length > 0) throw new ArgumentException($"Unexpected argument {a}.");
                    o.GamePath = a;
                    break;
            }
        }
        if (o.GamePath.Length == 0) throw new ArgumentException("No game folder given.");
        return o;
    }

    private static FitMode ParseFit(string value) =>
        Enum.TryParse<FitMode>(value, ignoreCase: true, out var mode)
            ? mode
            : throw new ArgumentException($"Fit mode must be fill, fit or stretch (got '{value}').");
}
