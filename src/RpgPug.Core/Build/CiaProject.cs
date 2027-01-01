using RpgPug.Core.Games;
using RpgPug.Core.Imaging;

namespace RpgPug.Core.Build;

/// <summary>Everything needed to build one CIA. The GUI edits this; the CLI fills it from arguments.</summary>
public sealed class CiaProject
{
    public static readonly string[] SystemModes = ["64MB", "72MB", "80MB", "96MB"];
    public static readonly string[] SystemModesExt = ["Legacy", "124MB"];

    public required GameInfo Game { get; init; }

    // Home Menu text (SMDH limits, in UTF-16 characters)
    public string ShortTitle { get; set; } = "";
    public string LongTitle { get; set; } = "";
    public string Publisher { get; set; } = "";

    public uint UniqueId { get; set; }
    public string ProductCode { get; set; } = "";

    // Icon: 48×48, opaque (the SMDH icon format has no alpha)
    public PixelImage? IconSource { get; set; }
    public string IconSourceDescription { get; set; } = "";
    public FitMode IconFit { get; set; } = FitMode.Fit;
    public Rgb IconBackground { get; set; } = Rgb.White;

    // Banner: 256×128 image + short WAV jingle
    public PixelImage? BannerSource { get; set; }
    public string BannerSourceDescription { get; set; } = "";
    public FitMode BannerFit { get; set; } = FitMode.Fill;
    public string? BannerAudioPath { get; set; }

    /// <summary>Whether the banner is a flat picture or the picture on a moving 3D card.</summary>
    public BannerMotion BannerMotion { get; set; } = BannerMotion.Still;

    /// <summary>Upscale small pixel art crisply (integer nearest-neighbour, then smooth downscale).</summary>
    public bool PixelArtScaling { get; set; } = true;

    // Game data
    public string? RtpPath { get; set; }
    public bool ExcludeWindowsBinaries { get; set; } = true;

    // Saves
    /// <summary>SD card folder under which each converted game gets a &lt;title id&gt; save folder.</summary>
    public string SaveRoot { get; set; } = SaveData.DefaultSaveRoot;
    /// <summary>Copy the game's Save##.lsd files to where the 3DS will look for them.</summary>
    public bool ExportPcSaves { get; set; } = true;
    /// <summary>
    /// Pack the PC saves into the CIA, for your own use: anyone who gets the CIA gets the saves. Off by default.
    /// Only for engines whose runtime reads them there (<see cref="SaveData.RuntimeReadsPackedSaves"/>).
    /// </summary>
    public bool IncludePcSaves { get; set; }
    /// <summary>SD card (or a folder standing in for it). Null: an "SD card" folder next to the CIA.</summary>
    public string? SdCardPath { get; set; }

    /// <summary>Where the exported saves' SD card root is on this PC.</summary>
    public string EffectiveSdCardPath =>
        !string.IsNullOrWhiteSpace(SdCardPath)
            ? SdCardPath
            : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(OutputPath)) ?? ".", SaveData.LocalSdFolderName);

    /// <summary>Build name written into romfs:/rpgcia.ini; the runtime logs it on line 1. Null: the CIA's file name.</summary>
    public string? BuildLabel { get; set; }
    public string EffectiveBuildLabel =>
        !string.IsNullOrWhiteSpace(BuildLabel) ? BuildLabel! : Path.GetFileNameWithoutExtension(OutputPath);

    // Memory layout: Old 3DS mode / New 3DS extended mode
    public string SystemMode { get; set; } = "64MB";
    /// <summary>"178MB" (dev units only; retail consoles show a black screen) is read as 124MB, the retail maximum.</summary>
    public string SystemModeExt
    {
        get => _systemModeExt;
        set => _systemModeExt = value == "178MB" ? "124MB" : value;
    }
    private string _systemModeExt = "124MB";

    /// <summary>Build a New 3DS-only title (platform Snake) so Home Menu grants the New 3DS memory mode.</summary>
    public bool NewOnly { get; set; }

    public required string OutputPath { get; set; }
    public bool KeepWorkFolder { get; set; }

    public PixelImage RenderIcon() =>
        ImageComposer.Compose(IconSource ?? GameAssets.PlaceholderIcon(), ImageComposer.IconSize, ImageComposer.IconSize,
            IconFit, PixelArtScaling, IconBackground);

    public PixelImage RenderBanner() =>
        ImageComposer.Compose(BannerSource ?? GameAssets.PlaceholderBanner(), ImageComposer.BannerWidth, ImageComposer.BannerHeight,
            BannerFit, PixelArtScaling, Rgb.Black);

    /// <summary>
    /// The "outputs" folder next to the program, so a downloaded copy keeps its CIAs in one obvious place.
    /// If the program sits somewhere read-only (e.g. Program Files), Documents\RpgPug\outputs instead.
    /// </summary>
    public static string DefaultOutputFolder => _defaultOutputFolder ??= FindDefaultOutputFolder();
    private static string? _defaultOutputFolder;

    private static string FindDefaultOutputFolder()
    {
        string beside = Path.Combine(AppContext.BaseDirectory, "outputs");
        try
        {
            Directory.CreateDirectory(beside);
            string probe = Path.Combine(beside, ".write-test-" + Guid.NewGuid().ToString("N")[..8]);
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return beside;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "RpgPug", "outputs");
        }
    }

    /// <summary>Builds a project with everything auto-detected from the game.</summary>
    public static CiaProject CreateDefault(GameInfo game, string? outputFolder = null)
    {
        var (icon, iconDesc) = GameAssets.LoadDefaultIcon(game);
        var (banner, bannerDesc) = GameAssets.LoadDefaultBanner(game);
        string folder = string.IsNullOrWhiteSpace(outputFolder) ? DefaultOutputFolder : outputFolder;

        return new CiaProject
        {
            Game = game,
            ShortTitle = Truncate(game.Title, 64),
            LongTitle = Truncate(game.Title, 128),
            Publisher = game.Engine.DisplayName(),
            UniqueId = TitleIds.FromTitle(game.Title),
            ProductCode = TitleIds.ProductCodeFromTitle(game.Title),
            IconSource = icon,
            IconSourceDescription = iconDesc,
            BannerSource = banner,
            BannerSourceDescription = bannerDesc,
            OutputPath = Path.Combine(folder, SafeFileName(game.Title) + ".cia"),
        };
    }

    /// <summary>Problems that would make the build fail or produce a broken CIA. Empty means OK.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();

        if (!Game.Engine.IsSupported())
            errors.Add($"{Game.Engine.DisplayName()} games can't be converted yet. {Game.Engine.SupportSummary()}");

        if (string.IsNullOrWhiteSpace(ShortTitle)) errors.Add("Short title is empty.");
        if (ShortTitle.Length > 64) errors.Add("Short title is longer than 64 characters.");
        if (LongTitle.Length > 128) errors.Add("Long title is longer than 128 characters.");
        if (Publisher.Length > 64) errors.Add("Publisher is longer than 64 characters.");

        if (!TitleIds.IsValid(UniqueId))
            errors.Add($"Unique ID must be between {TitleIds.Format(TitleIds.MinUniqueId)} and {TitleIds.Format(TitleIds.MaxUniqueId)}.");
        if (!TitleIds.IsValidProductCode(ProductCode))
            errors.Add("Product code must be 1–16 printable ASCII characters (e.g. CTR-P-ABCD).");

        if (!SystemModes.Contains(SystemMode)) errors.Add($"Unknown Old 3DS memory mode '{SystemMode}'.");
        if (!SystemModesExt.Contains(SystemModeExt)) errors.Add($"Unknown New 3DS memory mode '{SystemModeExt}'.");

        if (!string.IsNullOrWhiteSpace(BannerAudioPath))
        {
            if (!File.Exists(BannerAudioPath)) errors.Add("Banner sound file not found.");
            else if (!BannerAudioPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) errors.Add("Banner sound must be a .wav file.");
        }
        if (!BannerTemplate.IsAvailable(BannerMotion))
            errors.Add($"This copy of RpgPug has no \"{BannerMotion.DisplayName()}\" banner. Choose another banner motion.");
        if (!string.IsNullOrWhiteSpace(RtpPath) && !Directory.Exists(RtpPath)) errors.Add("RTP folder not found.");

        if (SaveData.ValidateSaveRoot(SaveRoot) is { } saveRootError) errors.Add(saveRootError);
        if (ExportPcSaves && !string.IsNullOrWhiteSpace(SdCardPath) && !Directory.Exists(SdCardPath))
            errors.Add("SD card folder not found. Insert the card or clear the path.");

        if (string.IsNullOrWhiteSpace(OutputPath)) errors.Add("Choose where to save the CIA.");
        else if (!OutputPath.EndsWith(".cia", StringComparison.OrdinalIgnoreCase)) errors.Add("Output file must end in .cia.");

        return errors;
    }

    public static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];

    public static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return cleaned.Length == 0 ? "game" : cleaned;
    }
}
