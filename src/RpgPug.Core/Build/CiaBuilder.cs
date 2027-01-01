using System.Reflection;
using RpgPug.Core.Games;

namespace RpgPug.Core.Build;

/// <summary>
/// The build pipeline:
///   1. render icon.png (48×48) and banner.png (256×128), prepare banner.wav
///   2. bannertool makesmdh   → icon.icn     (Home Menu icon + titles)
///   3. bannertool makebanner → banner.bnr   (top-screen banner + jingle; a moving banner goes in as banner.cgfx)
///   4. copy game (+ RTP) into romfs/
///   5. makerom -f cia with the EasyRPG ELF, RSF, icon, banner and RomFS → .cia
/// All intermediate files live in a temp work folder, and makerom runs inside it with
/// relative paths so spaces or non-ASCII characters in the user's paths can't break the RSF.
/// </summary>
public sealed class CiaBuilder(ToolPaths tools)
{
    public async Task<BuildResult> BuildAsync(CiaProject project, IProgress<BuildLog>? progress, CancellationToken ct)
    {
        void Log(BuildLogLevel level, string message) => progress?.Report(new BuildLog(level, message));

        var errors = project.Validate().Concat(tools.MissingToolErrors(project.Game.Engine)).ToList();
        if (errors.Count > 0) throw new BuildException(string.Join(Environment.NewLine, errors));

        string work = Path.Combine(Path.GetTempPath(), "RpgPug", $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}"[..24]);
        Directory.CreateDirectory(work);
        Log(BuildLogLevel.Info, $"Building {project.ShortTitle} ({TitleIds.Format(project.UniqueId)})");

        bool succeeded = false;
        try
        {
            // 1. Images and audio
            Log(BuildLogLevel.Info, "Rendering icon and banner…");
            await Task.Run(() =>
            {
                project.RenderIcon().SavePng(Path.Combine(work, "icon.png"));
                project.RenderBanner().SavePng(Path.Combine(work, "banner.png"));
            }, ct);

            string wav = Path.Combine(work, "banner.wav");
            if (!string.IsNullOrWhiteSpace(project.BannerAudioPath))
            {
                File.Copy(project.BannerAudioPath, wav);
                var duration = WavFile.GetDuration(wav);
                if (duration is null)
                    Log(BuildLogLevel.Warning, "Couldn't read the banner WAV's format; bannertool may reject it.");
                else if (duration > WavFile.MaxBannerDuration)
                    Log(BuildLogLevel.Warning, $"Banner sound is {duration.Value.TotalSeconds:0.0}s; the Home Menu only plays about 3s.");
            }
            else
            {
                WavFile.WriteSilence(wav);
            }

            if (new[] { project.ShortTitle, project.LongTitle, project.Publisher }.Any(s => s.Any(c => c > 127)))
                Log(BuildLogLevel.Warning, "Titles contain non-ASCII characters; some bannertool builds mangle these.");

            // 2–3. SMDH + banner
            await RunToolAsync(tools.BannerTool!, work, Log, ct,
                "makesmdh", "-s", project.ShortTitle, "-l", OrDefault(project.LongTitle, project.ShortTitle),
                "-p", OrDefault(project.Publisher, "Unknown"), "-i", "icon.png", "-o", "icon.icn");
            if (project.BannerMotion == BannerMotion.Still)
            {
                await RunToolAsync(tools.BannerTool!, work, Log, ct,
                    "makebanner", "-i", "banner.png", "-a", "banner.wav", "-o", "banner.bnr");
            }
            else
            {
                // The picture on a moving card: our template scene with the banner swapped in, packed by bannertool.
                byte[] cgfx = await Task.Run(() => BannerTemplate.Load(project.BannerMotion).Build(project.RenderBanner()), ct);
                if (cgfx.Length > BannerTemplate.MaxCgfxBytes)
                    throw new BuildException($"The {project.BannerMotion.DisplayName()} banner is {FormatSize(cgfx.Length)}; the HOME Menu allows {FormatSize(BannerTemplate.MaxCgfxBytes)}.");
                await File.WriteAllBytesAsync(Path.Combine(work, "banner.cgfx"), cgfx, ct);
                Log(BuildLogLevel.Info, $"Banner: {project.BannerMotion.DisplayName()} ({project.BannerMotion.Description()})");
                await RunToolAsync(tools.BannerTool!, work, Log, ct,
                    "makebanner", "-ci", "banner.cgfx", "-a", "banner.wav", "-o", "banner.bnr");
            }

            // 4. RomFS
            Log(BuildLogLevel.Info, "Staging RomFS…");
            bool mv = project.Game.Engine == EngineKind.Mv;
            // An MV game is its www folder (or the game folder itself in the newer layout without one).
            // RpgMV3DS reads it from romfs:/www/; the NW.js player around it is never used.
            string stageFrom = mv ? MvWebRoot(project.Game.RootPath) : project.Game.RootPath;
            string stageTo = mv ? Path.Combine(work, "romfs", MvRomFsFolder) : Path.Combine(work, "romfs");
            bool includeSaves = project.IncludePcSaves && SaveData.RuntimeReadsPackedSaves(project.Game.Engine);
            if (project.IncludePcSaves && !includeSaves)
                Log(BuildLogLevel.Warning, $"PC saves aren't put in the CIA: {ToolPaths.RuntimeName(project.Game.Engine)} only reads saves from the SD card.");
            var stats = await Task.Run(() => RomFsStager.Stage(stageFrom, stageTo,
                project.ExcludeWindowsBinaries || mv, mv ? null : project.RtpPath, m => Log(BuildLogLevel.Info, m), ct,
                // VxAce3DS lowercases every romfs path it opens (RomFS lookups are case-sensitive, RPG Maker's aren't).
                lowercaseNames: project.Game.Engine == EngineKind.VxAce,
                archiveName: project.Game.Engine == EngineKind.VxAce ? "Game.rgss3a" : null,
                // MV keeps PC saves and settings in www/save; the 3DS has its own on the SD card.
                skipFolders: mv ? ["save"] : null,
                includeSaves: includeSaves), ct);
            if (includeSaves && SaveData.CountSaves(project.Game.RootPath) is > 0 and var packed)
                Log(BuildLogLevel.Warning, $"{packed} PC save(s) are inside this CIA. Don't share it, or your saves go with it.");
            Log(BuildLogLevel.Info, $"RomFS: {stats.GameFiles + stats.RtpFiles} files, {FormatSize(stats.TotalBytes)}.");

            // VX Ace movies: the 3DS runtime can't decode Theora, so convert Movies/* to .vxm + .ogg.
            if (project.Game.Engine == EngineKind.VxAce)
                await ConvertMoviesAsync(Path.Combine(work, "romfs"), Log, ct);

            // Save location contract (romfs:/rpgcia.ini)
            string runtimeElf = tools.RuntimeElfFor(project.Game.Engine)!;
            string savePath = SaveData.SavePathOnSd(project.SaveRoot, project.UniqueId, runtimeHonoursManifest: true);
            SaveData.WriteManifest(Path.Combine(work, "romfs"), project, savePath, gameRoot: mv ? MvRomFsFolder : null,
                runtimeElf: runtimeElf);
            Log(BuildLogLevel.Info, $"Build \"{project.EffectiveBuildLabel}\", runtime {runtimeElf} " +
                $"(md5 {SaveData.RuntimeMd5(runtimeElf)}, {File.GetLastWriteTime(runtimeElf):yyyy-MM-dd HH:mm}).");
            if (RuntimeInspector.HonoursManifest(runtimeElf))
                Log(BuildLogLevel.Info, $"Saves on the 3DS: {savePath}");
            else
                Log(BuildLogLevel.Warning, $"The runtime set in Tools ({Path.GetFileName(runtimeElf)}) isn't the one that ships with " +
                    "RpgPug and ignores the save folder setting. Clear its path to use the bundled one.");

            // 5. makerom
            File.WriteAllText(Path.Combine(work, "app.rsf"), LoadRsfTemplate());
            const string outName = "out.cia";
            await RunToolAsync(tools.MakeRom!, work, Log, ct,
                "-f", "cia",
                "-o", outName,
                "-elf", runtimeElf,
                "-rsf", "app.rsf",
                "-icon", "icon.icn",
                "-banner", "banner.bnr",
                "-exefslogo",
                "-target", "t",
                $"-DAPP_TITLE={TitleIds.CodeName(project.ShortTitle)}",
                $"-DAPP_PRODUCT_CODE={project.ProductCode}",
                $"-DAPP_UNIQUE_ID={TitleIds.Format(project.UniqueId)}",
                "-DAPP_ROMFS=romfs",
                $"-DAPP_SYSTEM_MODE={project.SystemMode}",
                $"-DAPP_SYSTEM_MODE_EXT={project.SystemModeExt}",
                $"-DAPP_PLATFORM={(project.NewOnly ? "Snake" : "CTR")}");

            string built = Path.Combine(work, outName);
            if (!File.Exists(built)) throw new BuildException("makerom finished but produced no CIA.");

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(project.OutputPath))!);
            File.Move(built, project.OutputPath, overwrite: true);

            long size = new FileInfo(project.OutputPath).Length;
            Log(BuildLogLevel.Success, $"Done: {project.OutputPath} ({FormatSize(size)})");
            succeeded = true;
            LogDspFirmwareCheck(project.SdCardPath, Log);

            SaveExportResult? export = null;
            if (project.ExportPcSaves && SaveData.FindSaves(project.Game.RootPath).Count > 0)
            {
                try
                {
                    export = SaveData.ExportSaves(project.Game.RootPath, savePath, project.EffectiveSdCardPath);
                    LogSaveExport(export, string.IsNullOrWhiteSpace(project.SdCardPath), Log);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log(BuildLogLevel.Warning, $"The CIA is fine, but copying the PC saves failed: {ex.Message}");
                }
            }
            return new BuildResult(project.OutputPath, size, savePath, export);
        }
        finally
        {
            if (project.KeepWorkFolder || !succeeded)
            {
                Log(BuildLogLevel.Info, $"Work folder kept for inspection: {work}");
            }
            else
            {
                try { Directory.Delete(work, recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log(BuildLogLevel.Warning, $"Couldn't delete work folder {work}: {ex.Message}");
                }
            }
        }
    }

    /// <summary>Where an MV game sits in RomFS (romfs:/www/), as RpgMV3DS expects.</summary>
    public const string MvRomFsFolder = "www";

    /// <summary>The folder holding an MV game's index.html: www/ in the classic layout, else the game folder.</summary>
    public static string MvWebRoot(string gameRoot)
    {
        string www = Path.Combine(gameRoot, "www");
        return File.Exists(Path.Combine(www, "index.html")) ? www : gameRoot;
    }

    /// <summary>Shared by the build and the GUI/CLI "copy saves now" actions.</summary>
    public static void LogSaveExport(SaveExportResult export, bool toLocalFolder, Action<BuildLogLevel, string> log)
    {
        if (export.Copied.Count > 0)
            log(BuildLogLevel.Success, $"Copied {export.Copied.Count} PC save(s) to {export.TargetFolder}" +
                (toLocalFolder ? $" (copy the contents of the \"{SaveData.LocalSdFolderName}\" folder onto your SD card)." : "."));
        if (export.Skipped.Count > 0)
            log(BuildLogLevel.Warning, $"Didn't overwrite {string.Join(", ", export.Skipped)}: already there, and may hold 3DS progress. " +
                "Delete them first to replace them.");
        if (export.Copied.Count == 0 && export.Skipped.Count == 0)
            log(BuildLogLevel.Info, "The game folder has no PC saves to copy.");
    }

    /// <summary>
    /// Sound on real hardware needs sd:/3ds/dspfirm.cdc, which homebrew may not ship (see README).
    /// We can only look when the SD card is reachable as a folder; most people send CIAs over the
    /// network instead, so without one we just remind them.
    /// </summary>
    public static void LogDspFirmwareCheck(string? sdCardPath, Action<BuildLogLevel, string> log)
    {
        if (string.IsNullOrWhiteSpace(sdCardPath) || !Directory.Exists(sdCardPath))
        {
            log(BuildLogLevel.Info, "On a real 3DS, sound needs sd:/3ds/dspfirm.cdc (most setups already have it; " +
                                    "if the game is silent, run DSP1 once, see the README).");
            return;
        }
        string firm = Path.Combine(sdCardPath, "3ds", "dspfirm.cdc");
        if (File.Exists(firm))
            log(BuildLogLevel.Info, $"Found {firm}, so sound will work.");
        else
            log(BuildLogLevel.Warning, $"{firm} is missing, so the game will be silent on this 3DS. " +
                                       "Run DSP1 once on the console to create it (see the README).");
    }

    private string LoadRsfTemplate()
    {
        if (!string.IsNullOrWhiteSpace(tools.RsfTemplate)) return File.ReadAllText(tools.RsfTemplate);

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("RpgPug.Core.template.rsf")
            ?? throw new InvalidOperationException("Built-in RSF template is missing from the assembly.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private async Task ConvertMoviesAsync(string romfs, Action<BuildLogLevel, string> log, CancellationToken ct)
    {
        var moviesDir = Directory.EnumerateDirectories(romfs)
            .FirstOrDefault(d => string.Equals(Path.GetFileName(d), "Movies", StringComparison.OrdinalIgnoreCase));
        if (moviesDir is null || !Directory.EnumerateFiles(moviesDir)
                .Any(f => MovieConverter.MovieExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)))
            return;

        if (tools.Ffmpeg is null || tools.Ffprobe is null)
        {
            log(BuildLogLevel.Warning, "The game has movies, but ffmpeg/ffprobe weren't found, so they'll be skipped in game. " +
                                       "Put ffmpeg.exe and ffprobe.exe in the tools folder or on PATH.");
            return;
        }
        log(BuildLogLevel.Info, "Converting movies for the 3DS…");
        int n = await MovieConverter.ConvertAllAsync(romfs, tools.Ffmpeg, tools.Ffprobe, log, ct);
        log(BuildLogLevel.Info, $"Converted {n} movie(s).");
    }

    private static async Task RunToolAsync(string exe, string workDir, Action<BuildLogLevel, string> log,
        CancellationToken ct, params string[] args)
    {
        string name = Path.GetFileNameWithoutExtension(exe);
        log(BuildLogLevel.Tool, $"> {name} {string.Join(' ', args.Select(Quote))}");
        int code = await ProcessRunner.RunAsync(exe, args, workDir, line => log(BuildLogLevel.Tool, line), ct);
        if (code != 0) throw new BuildException($"{name} failed with exit code {code}. See the log above.");
    }

    private static string Quote(string arg) => arg.Contains(' ') ? $"\"{arg}\"" : arg;

    private static string OrDefault(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.00} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes} B",
    };
}
