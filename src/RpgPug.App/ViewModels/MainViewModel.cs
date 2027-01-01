using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using RpgPug.App.Mvvm;
using RpgPug.App.Services;
using RpgPug.Core.Build;
using RpgPug.Core.Games;
using RpgPug.Core.Imaging;

namespace RpgPug.App.ViewModels;

/// <summary>A selectable image file, shown by its path relative to the game folder.</summary>
public sealed record ImageChoice(string Path, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One choice in the banner-motion selector.</summary>
public sealed record MotionChoice(BannerMotion Motion, bool IsAvailable)
{
    public string Name => Motion.DisplayName();
    public string Description => IsAvailable ? Motion.Description() : "Not included in this copy of RpgPug.";
}

public sealed class MainViewModel : ObservableObject
{
    private const string WavFilter = "WAV audio|*.wav";
    private const string PngFilter = "PNG image|*.png";

    // Properties that are outputs of validation/rendering; changing them must not re-trigger validation.
    private static readonly HashSet<string> DerivedProperties =
    [
        nameof(ValidationSummary), nameof(CanBuild), nameof(IconPreview), nameof(BannerPreview),
        nameof(StatusText), nameof(AudioInfo), nameof(ToolStatus), nameof(ToolsReady), nameof(ToolsHeader),
        nameof(LastBuiltCia), nameof(IconSourceLabel), nameof(BannerSourceLabel),
        nameof(OldModelStatus), nameof(OldModelDetails), nameof(OldModelConcern), nameof(NewModelStatus), nameof(NewModelConcern),
        nameof(IsCustomPreset),
        nameof(SaveLocationText), nameof(SaveLocationWarning), nameof(PcSavesText),
        nameof(CanIncludePcSaves), nameof(IncludePcSavesHint),
        nameof(Problems), nameof(ShowLog), nameof(HasGameNotes), nameof(GameTitle), nameof(MovingBanner),
    ];

    private readonly IDialogService _dialogs;
    private readonly AppSettings _settings;
    private ToolPaths _resolvedTools = new();
    private CancellationTokenSource? _buildCts;
    private bool _suppressCandidateLoad;

    public MainViewModel(IDialogService dialogs, AppSettings settings)
    {
        _dialogs = dialogs;
        _settings = settings;

        _makeRomPath = settings.Tools.MakeRom ?? "";
        _bannerToolPath = settings.Tools.BannerTool ?? "";
        _runtimeElfPath = settings.Tools.RuntimeElf ?? "";
        _vxAceElfPath = settings.Tools.VxAceElf ?? "";
        _mvElfPath = settings.Tools.MvElf ?? "";
        _saveRoot = string.IsNullOrWhiteSpace(settings.SaveRoot) ? SaveData.DefaultSaveRoot : settings.SaveRoot;
        _sdCardPath = settings.SdCardPath ?? "";
        _outputFolder = settings.EffectiveOutputFolder;

        BrowseGameCommand = new RelayCommand(BrowseGame, () => !IsBuilding);
        LoadGameCommand = new RelayCommand(p => { if (p is string path) LoadGame(path); }, _ => !IsBuilding);
        ReloadGameCommand = new RelayCommand(() => LoadGame(GameFolder), () => HasGame && !IsBuilding);

        AutoIconCommand = new RelayCommand(AutoIcon, () => HasGame);
        LoadIconCommand = new RelayCommand(LoadIcon);
        ExportIconCommand = new RelayCommand(() => ExportPng("icon", RenderIcon));
        AutoBannerCommand = new RelayCommand(AutoBanner, () => HasGame);
        LoadBannerCommand = new RelayCommand(LoadBanner);
        ExportBannerCommand = new RelayCommand(() => ExportPng("banner", RenderBanner));

        BrowseAudioCommand = new RelayCommand(BrowseAudio);
        ClearAudioCommand = new RelayCommand(() => BannerAudioPath = "", () => BannerAudioPath.Length > 0);
        BrowseRtpCommand = new RelayCommand(BrowseRtp);
        ClearRtpCommand = new RelayCommand(() => RtpFolder = "", () => RtpFolder.Length > 0);
        BrowseOutputCommand = new RelayCommand(BrowseOutput);
        ResetOutputFolderCommand = new RelayCommand(() => OutputFolder = CiaProject.DefaultOutputFolder,
            () => !SameFolder(OutputFolder, CiaProject.DefaultOutputFolder));
        OpenOutputFolderCommand = new RelayCommand(OpenOutputFolder, () => !string.IsNullOrWhiteSpace(OutputFolder));

        ResetSaveRootCommand = new RelayCommand(() => SaveRoot = SaveData.DefaultSaveRoot,
            () => SaveRoot != SaveData.DefaultSaveRoot);
        BrowseSdCardCommand = new RelayCommand(BrowseSdCard);
        ClearSdCardCommand = new RelayCommand(() => SdCardPath = "", () => SdCardPath.Length > 0);
        CopySavesNowCommand = new RelayCommand(CopySavesNow, () => PcSaveCount > 0 && !IsBuilding);

        IdFromTitleCommand = new RelayCommand(() => UniqueIdText = TitleIds.Format(TitleIds.FromTitle(ShortTitle)));
        RandomIdCommand = new RelayCommand(() => UniqueIdText = TitleIds.Format(TitleIds.Random()));

        BrowseMakeRomCommand = new RelayCommand(() => BrowseTool("makerom.exe", "makerom|makerom.exe|Programs|*.exe", v => MakeRomPath = v));
        BrowseBannerToolCommand = new RelayCommand(() => BrowseTool("bannertool.exe", "bannertool|bannertool.exe|Programs|*.exe", v => BannerToolPath = v));
        BrowseElfCommand = new RelayCommand(() => BrowseTool("EasyRPG Player 3DS ELF", "ELF|*.elf|All files|*.*", v => RuntimeElfPath = v));
        BrowseVxAceElfCommand = new RelayCommand(() => BrowseTool("VxAce3DS runtime ELF", "ELF|*.elf|All files|*.*", v => VxAceElfPath = v));
        BrowseMvElfCommand = new RelayCommand(() => BrowseTool("RpgMV3DS runtime ELF", "ELF|*.elf|All files|*.*", v => MvElfPath = v));
        OpenToolsFolderCommand = new RelayCommand(OpenToolsFolder);

        BuildCommand = new AsyncRelayCommand(BuildAsync, () => CanBuild);
        CancelBuildCommand = new RelayCommand(() => _buildCts?.Cancel(), () => IsBuilding);
        RevealOutputCommand = new RelayCommand(() => _dialogs.RevealInExplorer(LastBuiltCia!), () => LastBuiltCia is not null);
        ClearLogCommand = new RelayCommand(LogEntries.Clear);
        HideLogCommand = new RelayCommand(() => ShowLog = false);

        RefreshToolStatus();
        UpdateIconPreview();
        UpdateBannerPreview();
        UpdateAudioInfo();
        Revalidate();
    }

    // ---- Commands -------------------------------------------------------------------------

    public ICommand BrowseGameCommand { get; }
    public ICommand LoadGameCommand { get; }
    public ICommand ReloadGameCommand { get; }
    public ICommand AutoIconCommand { get; }
    public ICommand LoadIconCommand { get; }
    public ICommand ExportIconCommand { get; }
    public ICommand AutoBannerCommand { get; }
    public ICommand LoadBannerCommand { get; }
    public ICommand ExportBannerCommand { get; }
    public ICommand BrowseAudioCommand { get; }
    public ICommand ClearAudioCommand { get; }
    public ICommand BrowseRtpCommand { get; }
    public ICommand ClearRtpCommand { get; }
    public ICommand BrowseOutputCommand { get; }
    public ICommand ResetOutputFolderCommand { get; }
    public ICommand OpenOutputFolderCommand { get; }
    public ICommand ResetSaveRootCommand { get; }
    public ICommand BrowseSdCardCommand { get; }
    public ICommand ClearSdCardCommand { get; }
    public ICommand CopySavesNowCommand { get; }
    public ICommand IdFromTitleCommand { get; }
    public ICommand RandomIdCommand { get; }
    public ICommand BrowseMakeRomCommand { get; }
    public ICommand BrowseBannerToolCommand { get; }
    public ICommand BrowseElfCommand { get; }
    public ICommand BrowseVxAceElfCommand { get; }
    public ICommand BrowseMvElfCommand { get; }
    public ICommand OpenToolsFolderCommand { get; }
    public ICommand BuildCommand { get; }
    public ICommand CancelBuildCommand { get; }
    public ICommand RevealOutputCommand { get; }
    public ICommand ClearLogCommand { get; }
    public ICommand HideLogCommand { get; }

    // ---- Game -----------------------------------------------------------------------------

    private GameInfo? _game;
    public GameInfo? Game
    {
        get => _game;
        private set
        {
            if (!SetProperty(ref _game, value)) return;
            OnPropertyChanged(nameof(HasGame));
            OnPropertyChanged(nameof(EngineText));
            OnPropertyChanged(nameof(IsGameSupported));
            OnPropertyChanged(nameof(SupportText));
            OnPropertyChanged(nameof(GameTitle));
        }
    }

    private string _gameFolder = "";
    public string GameFolder { get => _gameFolder; private set => SetProperty(ref _gameFolder, value); }

    public bool HasGame => Game is not null;
    public string EngineText => Game?.Engine.DisplayName() ?? "No game loaded";
    public bool IsGameSupported => Game?.Engine.IsSupported() == true;
    public string SupportText => Game is null
        ? "Drop a game folder anywhere on this window, or click Open game."
        : Game.Engine.SupportSummary();

    public string GameTitle => Game?.Title ?? "";

    /// <summary>Detection notes, minus any that only repeat <see cref="SupportText"/> (already shown under the title).</summary>
    public ObservableCollection<string> GameNotes { get; } = [];

    public bool HasGameNotes => GameNotes.Count > 0;

    // ---- Home Menu text / IDs -------------------------------------------------------------

    private string _shortTitle = "";
    public string ShortTitle
    {
        get => _shortTitle;
        set { if (SetProperty(ref _shortTitle, value)) OnPropertyChanged(nameof(OutputPath)); }
    }

    private string _longTitle = "";
    public string LongTitle { get => _longTitle; set => SetProperty(ref _longTitle, value); }

    private string _publisher = "";
    public string Publisher { get => _publisher; set => SetProperty(ref _publisher, value); }

    private string _uniqueIdText = "";
    public string UniqueIdText { get => _uniqueIdText; set => SetProperty(ref _uniqueIdText, value); }

    private string _productCode = "";
    public string ProductCode { get => _productCode; set => SetProperty(ref _productCode, value); }

    // ---- Icon ------------------------------------------------------------------------------

    public IReadOnlyList<FitMode> FitModes { get; } = Enum.GetValues<FitMode>();

    private PixelImage? _iconSource;
    private string _iconSourceLabel = "Placeholder";
    public string IconSourceLabel { get => _iconSourceLabel; private set => SetProperty(ref _iconSourceLabel, value); }

    private FitMode _iconFit = FitMode.Fit;
    public FitMode IconFit
    {
        get => _iconFit;
        set { if (SetProperty(ref _iconFit, value)) UpdateIconPreview(); }
    }

    private string _iconBackgroundText = Rgb.White.ToString();
    public string IconBackgroundText
    {
        get => _iconBackgroundText;
        set { if (SetProperty(ref _iconBackgroundText, value)) UpdateIconPreview(); }
    }

    private BitmapSource? _iconPreview;
    public BitmapSource? IconPreview { get => _iconPreview; private set => SetProperty(ref _iconPreview, value); }

    // ---- Banner ----------------------------------------------------------------------------

    private PixelImage? _bannerSource;
    private string _bannerSourceLabel = "Placeholder";
    public string BannerSourceLabel { get => _bannerSourceLabel; private set => SetProperty(ref _bannerSourceLabel, value); }

    public ObservableCollection<ImageChoice> BannerCandidates { get; } = [];

    private ImageChoice? _selectedBannerCandidate;
    public ImageChoice? SelectedBannerCandidate
    {
        get => _selectedBannerCandidate;
        set
        {
            if (!SetProperty(ref _selectedBannerCandidate, value) || value is null || _suppressCandidateLoad) return;
            if (TryLoadImage(value.Path, out var image)) SetBanner(image, value.Label);
        }
    }

    private FitMode _bannerFit = FitMode.Fill;
    public FitMode BannerFit
    {
        get => _bannerFit;
        set { if (SetProperty(ref _bannerFit, value)) UpdateBannerPreview(); }
    }

    private BitmapSource? _bannerPreview;
    public BitmapSource? BannerPreview { get => _bannerPreview; private set => SetProperty(ref _bannerPreview, value); }

    public IReadOnlyList<MotionChoice> MotionChoices { get; } =
        Enum.GetValues<BannerMotion>().Select(m => new MotionChoice(m, BannerTemplate.IsAvailable(m))).ToArray();

    private MotionChoice? _selectedMotion;
    /// <summary>Still, or the picture on a moving card. The preview animates the same keyframes the 3DS plays.</summary>
    public MotionChoice SelectedMotion
    {
        get => _selectedMotion ??= MotionChoices[0];
        set
        {
            if (value is null || !SetProperty(ref _selectedMotion, value)) return;
            MovingBanner = value.Motion != BannerMotion.Still && value.IsAvailable ? TryLoadTemplate(value.Motion) : null;
        }
    }

    private BannerTemplate? _movingBanner;
    /// <summary>The template the preview animates; null for a still banner.</summary>
    public BannerTemplate? MovingBanner { get => _movingBanner; private set => SetProperty(ref _movingBanner, value); }

    private BannerTemplate? TryLoadTemplate(BannerMotion motion)
    {
        try
        {
            return BannerTemplate.Load(motion);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            AddLog(BuildLogLevel.Error, $"Couldn't load the {motion.DisplayName()} banner: {ex.Message}");
            return null;
        }
    }

    private bool _pixelArtScaling = true;
    public bool PixelArtScaling
    {
        get => _pixelArtScaling;
        set
        {
            if (!SetProperty(ref _pixelArtScaling, value)) return;
            UpdateIconPreview();
            UpdateBannerPreview();
        }
    }

    private string _bannerAudioPath = "";
    public string BannerAudioPath
    {
        get => _bannerAudioPath;
        set { if (SetProperty(ref _bannerAudioPath, value)) UpdateAudioInfo(); }
    }

    private string _audioInfo = "";
    public string AudioInfo { get => _audioInfo; private set => SetProperty(ref _audioInfo, value); }

    // ---- Game data / memory ----------------------------------------------------------------

    private string _rtpFolder = "";
    public string RtpFolder { get => _rtpFolder; set => SetProperty(ref _rtpFolder, value); }

    private bool _excludeWindowsBinaries = true;
    public bool ExcludeWindowsBinaries { get => _excludeWindowsBinaries; set => SetProperty(ref _excludeWindowsBinaries, value); }

    // ---- Target models ---------------------------------------------------------------------

    public IReadOnlyList<TargetPreset> TargetPresets => TargetPreset.Choices;

    private TargetPreset _selectedPreset = TargetPreset.AllModels;
    public TargetPreset SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (!SetProperty(ref _selectedPreset, value)) return;
            if (value != TargetPreset.Custom)
            {
                SystemMode = value.SystemMode;
                SystemModeExt = value.SystemModeExt;
            }
            NewOnly = value.NewOnly;
            OnPropertyChanged(nameof(IsCustomPreset));
        }
    }

    public bool IsCustomPreset => SelectedPreset == TargetPreset.Custom;

    /// <summary>Set by the New 3DS-only preset: the CIA is marked New 3DS-only so it gets the full 124MB.</summary>
    public bool NewOnly { get; private set; }

    private string _oldModelStatus = "Load a game to check.";
    /// <summary>Assessment for 3DS / 3DS XL / 2DS.</summary>
    public string OldModelStatus { get => _oldModelStatus; private set => SetProperty(ref _oldModelStatus, value); }

    private string _oldModelDetails = "";
    public string OldModelDetails { get => _oldModelDetails; private set => SetProperty(ref _oldModelDetails, value); }

    private bool _oldModelConcern;
    public bool OldModelConcern { get => _oldModelConcern; private set => SetProperty(ref _oldModelConcern, value); }

    private string _newModelStatus = "";
    public string NewModelStatus { get => _newModelStatus; private set => SetProperty(ref _newModelStatus, value); }

    private bool _newModelConcern;
    public bool NewModelConcern { get => _newModelConcern; private set => SetProperty(ref _newModelConcern, value); }

    private void UpdatePerformance(GameInfo game)
    {
        NewModelConcern = game.Engine == EngineKind.Mv;
        NewModelStatus = NewModelConcern
            ? "Experimental: runs, but very slowly and without sound."
            : "Full speed: 804 MHz CPU and L2 cache are switched on.";

        var report = game.Performance;
        if (report is null)
        {
            // Only 2000/2003 games are analysed. VX Ace and MV games need the New 3DS's speed.
            OldModelConcern = game.Engine is EngineKind.VxAce or EngineKind.Mv;
            OldModelStatus = game.Engine switch
            {
                EngineKind.VxAce => "Likely too slow: VX Ace games need a New 3DS.",
                EngineKind.Mv => "Won't run: MV games need a New 3DS.",
                _ => "Not checked (this engine can't be converted).",
            };
            OldModelDetails = "";
            return;
        }

        OldModelConcern = report.HasConcerns;
        OldModelStatus = report.HasConcerns ? "May run slowly or run out of memory:" : "Should run fine.";
        var lines = report.Concerns.Select(c => "• " + c).ToList();
        if (report.MemoryHeavy)
            lines.Add("Tip: if it crashes or freezes in picture-heavy scenes, rebuild with a \"Big game\" preset.");
        OldModelDetails = string.Join(Environment.NewLine, lines);
    }

    public IReadOnlyList<string> SystemModes => CiaProject.SystemModes;
    public IReadOnlyList<string> SystemModesExt => CiaProject.SystemModesExt;

    private string _systemMode = "64MB";
    public string SystemMode { get => _systemMode; set => SetProperty(ref _systemMode, value); }

    private string _systemModeExt = "124MB";
    public string SystemModeExt { get => _systemModeExt; set => SetProperty(ref _systemModeExt, value); }

    // ---- Saves -----------------------------------------------------------------------------

    private string _saveRoot;
    public string SaveRoot
    {
        get => _saveRoot;
        set
        {
            if (!SetProperty(ref _saveRoot, value)) return;
            _settings.SaveRoot = value.Trim();
            _settings.Save();
        }
    }

    private string _sdCardPath;
    public string SdCardPath
    {
        get => _sdCardPath;
        set
        {
            if (!SetProperty(ref _sdCardPath, value)) return;
            _settings.SdCardPath = NullIfEmpty(value);
            _settings.Save();
        }
    }

    private bool _exportPcSaves = true;
    public bool ExportPcSaves { get => _exportPcSaves; set => SetProperty(ref _exportPcSaves, value); }

    private int _pcSaveCount;
    public int PcSaveCount
    {
        get => _pcSaveCount;
        private set { if (SetProperty(ref _pcSaveCount, value)) OnPropertyChanged(nameof(PcSavesText)); }
    }

    private bool _includePcSaves;
    /// <summary>Pack the PC saves into the CIA. Never remembered: it starts off for every game that is opened.</summary>
    public bool IncludePcSaves
    {
        get => _includePcSaves;
        set { if (SetProperty(ref _includePcSaves, value)) OnPropertyChanged(nameof(IncludePcSavesHint)); }
    }

    public bool CanIncludePcSaves => PcSaveCount > 0 && Game is { } g && SaveData.RuntimeReadsPackedSaves(g.Engine);

    public string IncludePcSavesHint =>
        IncludePcSaves ? "Don't share this CIA: your saves go with it."
        : Game is { } g && !SaveData.RuntimeReadsPackedSaves(g.Engine) ? "Only works for VX Ace and MV games. This one reads saves from the SD card only."
        : "For your own use. A save made on the 3DS is used instead of the packed one.";

    public string PcSavesText => PcSaveCount switch
    {
        0 => "No PC saves in the game folder.",
        1 => "Copy the game's PC save to the 3DS save folder (1 found)",
        _ => $"Copy the game's PC saves to the 3DS save folder ({PcSaveCount} found)",
    };

    private string _saveLocationText = "";
    /// <summary>Where this game's saves will be on the 3DS, updated as the ID / save folder / runtime change.</summary>
    public string SaveLocationText { get => _saveLocationText; private set => SetProperty(ref _saveLocationText, value); }

    private string _saveLocationWarning = "";
    public string SaveLocationWarning { get => _saveLocationWarning; private set => SetProperty(ref _saveLocationWarning, value); }

    private void UpdateSaveLocation()
    {
        if (!TitleIds.TryParse(UniqueIdText, out var id) || !TitleIds.IsValid(id) || SaveData.ValidateSaveRoot(SaveRoot) is not null)
        {
            SaveLocationText = "(needs a valid unique ID and save folder)";
            SaveLocationWarning = "";
            return;
        }

        // The bundled runtimes read the save folder from the CIA. Only a custom runtime set in Tools might not.
        string? elf = Game is null ? null : _resolvedTools.RuntimeElfFor(Game.Engine);
        bool customRuntime = File.Exists(elf) && !RuntimeInspector.HonoursManifest(elf);
        SaveLocationText = SaveData.SavePathOnSd(SaveRoot, id, !customRuntime);
        SaveLocationWarning = customRuntime
            ? $"The runtime set in Tools ({Path.GetFileName(elf)}) isn't the bundled one and ignores the folder above. " +
              "Clear its path in Tools to use the bundled runtime."
            : "";
    }

    private void BrowseSdCard()
    {
        var folder = _dialogs.PickFolder("Select your 3DS SD card (its root folder)", NullIfEmpty(SdCardPath));
        if (folder is not null) SdCardPath = folder;
    }

    private void CopySavesNow()
    {
        var errors = new List<string>();
        var project = TryCreateProject(errors);
        if (project is null || errors.Count > 0 || SaveData.ValidateSaveRoot(SaveRoot) is not null)
        {
            _dialogs.ShowError("Can't copy saves", "Fix the unique ID and save folder first.");
            return;
        }
        if (!string.IsNullOrWhiteSpace(project.SdCardPath) && !Directory.Exists(project.SdCardPath))
        {
            _dialogs.ShowError("Can't copy saves", "The SD card folder doesn't exist. Insert the card or clear the path.");
            return;
        }

        try
        {
            var export = SaveData.ExportSaves(project.Game.RootPath, SaveLocationText, project.EffectiveSdCardPath);
            CiaBuilder.LogSaveExport(export, string.IsNullOrWhiteSpace(project.SdCardPath), AddLog);
            StatusText = $"Copied {export.Copied.Count} save(s)";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError("Copying saves failed", ex.Message);
        }
    }

    // ---- Output ----------------------------------------------------------------------------

    private string _outputFolder;
    /// <summary>Folder every built CIA goes to (point it at the SD card to skip copying).</summary>
    public string OutputFolder
    {
        get => _outputFolder;
        set
        {
            if (!SetProperty(ref _outputFolder, value)) return;
            OnPropertyChanged(nameof(OutputPath));
            _settings.OutputFolder = string.IsNullOrWhiteSpace(value) || SameFolder(value, CiaProject.DefaultOutputFolder)
                ? null : value.Trim();
            _settings.Save();
        }
    }

    /// <summary>The CIA this build will write: the output folder plus the short title.</summary>
    public string OutputPath =>
        string.IsNullOrWhiteSpace(OutputFolder) || string.IsNullOrWhiteSpace(ShortTitle)
            ? ""
            : Path.Combine(OutputFolder.Trim(), CiaProject.SafeFileName(ShortTitle) + ".cia");

    private static bool SameFolder(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        try
        {
            return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a.Trim())),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(b.Trim())), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    // ---- Tools -----------------------------------------------------------------------------

    private string _makeRomPath;
    public string MakeRomPath
    {
        get => _makeRomPath;
        set { if (SetProperty(ref _makeRomPath, value)) SaveToolPaths(); }
    }

    private string _bannerToolPath;
    public string BannerToolPath
    {
        get => _bannerToolPath;
        set { if (SetProperty(ref _bannerToolPath, value)) SaveToolPaths(); }
    }

    private string _runtimeElfPath;
    public string RuntimeElfPath
    {
        get => _runtimeElfPath;
        set { if (SetProperty(ref _runtimeElfPath, value)) SaveToolPaths(); }
    }

    private string _vxAceElfPath;
    public string VxAceElfPath
    {
        get => _vxAceElfPath;
        set { if (SetProperty(ref _vxAceElfPath, value)) SaveToolPaths(); }
    }

    private string _mvElfPath;
    public string MvElfPath
    {
        get => _mvElfPath;
        set { if (SetProperty(ref _mvElfPath, value)) SaveToolPaths(); }
    }

    private string _toolStatus = "";
    public string ToolStatus { get => _toolStatus; private set => SetProperty(ref _toolStatus, value); }

    private bool _toolsReady;
    public bool ToolsReady { get => _toolsReady; private set => SetProperty(ref _toolsReady, value); }

    public string ToolsHeader => ToolsReady ? "Tools: all found" : "Tools: some missing";

    // ---- Build state -----------------------------------------------------------------------

    private bool _isBuilding;
    public bool IsBuilding
    {
        get => _isBuilding;
        private set { if (SetProperty(ref _isBuilding, value)) OnPropertyChanged(nameof(CanBuild)); }
    }

    private string _validationSummary = "";
    public string ValidationSummary { get => _validationSummary; private set => SetProperty(ref _validationSummary, value); }

    public bool CanBuild => !IsBuilding && ValidationSummary.Length == 0;

    private IReadOnlyList<string> _problems = [];
    /// <summary>What stops the build, one line each (the same as <see cref="ValidationSummary"/>).</summary>
    public IReadOnlyList<string> Problems { get => _problems; private set => SetProperty(ref _problems, value); }

    private bool _showLog;
    /// <summary>Whether the log drawer is open. Opens by itself when a build starts or something goes wrong.</summary>
    public bool ShowLog { get => _showLog; set => SetProperty(ref _showLog, value); }

    private string _statusText = "Ready";
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }

    private string? _lastBuiltCia;
    public string? LastBuiltCia { get => _lastBuiltCia; private set => SetProperty(ref _lastBuiltCia, value); }

    public ObservableCollection<BuildLog> LogEntries { get; } = [];

    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName is not null && !DerivedProperties.Contains(propertyName)) Revalidate();
    }

    // ---- Game loading ----------------------------------------------------------------------

    private void BrowseGame()
    {
        var folder = _dialogs.PickFolder("Select the RPG Maker game folder", _settings.LastGameFolder);
        if (folder is not null) LoadGame(folder);
    }

    public void LoadGame(string path)
    {
        GameInfo game;
        CiaProject defaults;
        try
        {
            game = GameDetector.Detect(path);
            defaults = CiaProject.CreateDefault(game, OutputFolder);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _dialogs.ShowError("Couldn't open game", ex.Message);
            return;
        }

        Game = game;
        GameFolder = game.RootPath;
        GameNotes.Clear();
        foreach (var note in game.Notes.Where(n => n != SupportText)) GameNotes.Add(note);
        OnPropertyChanged(nameof(HasGameNotes));

        ShortTitle = defaults.ShortTitle;
        LongTitle = defaults.LongTitle;
        Publisher = defaults.Publisher;
        UniqueIdText = TitleIds.Format(defaults.UniqueId);
        ProductCode = defaults.ProductCode;

        _suppressCandidateLoad = true;
        BannerCandidates.Clear();
        foreach (var candidate in game.TitleImageCandidates)
            BannerCandidates.Add(new ImageChoice(candidate, GameAssets.Relative(game, candidate)));
        SelectedBannerCandidate = BannerCandidates.FirstOrDefault();
        _suppressCandidateLoad = false;

        SetIcon(defaults.IconSource, defaults.IconSourceDescription);
        SetBanner(defaults.BannerSource, defaults.BannerSourceDescription);

        _settings.LastGameFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(game.RootPath));
        _settings.Save();

        UpdatePerformance(game);
        PcSaveCount = SaveData.CountSaves(game.RootPath);
        IncludePcSaves = false;
        OnPropertyChanged(nameof(CanIncludePcSaves));
        OnPropertyChanged(nameof(IncludePcSavesHint));

        AddLog(game.Engine.IsSupported() ? BuildLogLevel.Info : BuildLogLevel.Warning,
            $"Detected {game.Engine.DisplayName()}: \"{game.Title}\" in {game.RootPath}");
        foreach (var note in game.Notes) AddLog(BuildLogLevel.Warning, note);
        foreach (var concern in game.Performance?.Concerns ?? [])
            AddLog(BuildLogLevel.Warning, "Original 3DS: " + concern);
        StatusText = $"Loaded {game.Title}";
    }

    // ---- Icon / banner ---------------------------------------------------------------------

    private void AutoIcon()
    {
        if (Game is null) return;
        var (image, description) = GameAssets.LoadDefaultIcon(Game);
        SetIcon(image, description);
    }

    private void LoadIcon()
    {
        var file = _dialogs.OpenFile("Choose an icon image (or a program to take its icon)", ImageLoader.OpenFileFilter, GameFolder);
        if (file is not null && TryLoadImage(file, out var image)) SetIcon(image, Path.GetFileName(file));
    }

    private void SetIcon(PixelImage? image, string description)
    {
        _iconSource = image;
        IconSourceLabel = image is null ? description : $"{description}  [{image.Width}×{image.Height}]";
        UpdateIconPreview();
    }

    private void AutoBanner()
    {
        if (Game is null) return;
        var (image, description) = GameAssets.LoadDefaultBanner(Game);
        _suppressCandidateLoad = true;
        SelectedBannerCandidate = BannerCandidates.FirstOrDefault();
        _suppressCandidateLoad = false;
        SetBanner(image, description);
    }

    private void LoadBanner()
    {
        var file = _dialogs.OpenFile("Choose a banner image", ImageLoader.OpenFileFilter, GameFolder);
        if (file is null || !TryLoadImage(file, out var image)) return;
        _suppressCandidateLoad = true;
        SelectedBannerCandidate = null;
        _suppressCandidateLoad = false;
        SetBanner(image, Path.GetFileName(file));
    }

    private void SetBanner(PixelImage? image, string description)
    {
        _bannerSource = image;
        BannerSourceLabel = image is null ? description : $"{description}  [{image.Width}×{image.Height}]";
        UpdateBannerPreview();
    }

    private PixelImage RenderIcon() =>
        ImageComposer.Compose(_iconSource ?? GameAssets.PlaceholderIcon(), ImageComposer.IconSize, ImageComposer.IconSize,
            IconFit, PixelArtScaling, Rgb.TryParse(IconBackgroundText, out var bg) ? bg : Rgb.White);

    private PixelImage RenderBanner() =>
        ImageComposer.Compose(_bannerSource ?? GameAssets.PlaceholderBanner(), ImageComposer.BannerWidth, ImageComposer.BannerHeight,
            BannerFit, PixelArtScaling, Rgb.Black);

    private void UpdateIconPreview() => IconPreview = RenderIcon().ToBitmapSource();

    private void UpdateBannerPreview() => BannerPreview = RenderBanner().ToBitmapSource();

    private void ExportPng(string name, Func<PixelImage> render)
    {
        var file = _dialogs.SaveFile($"Export {name}", PngFilter, $"{name}.png", _settings.LastOutputFolder);
        if (file is null) return;
        try
        {
            render().SavePng(file);
            AddLog(BuildLogLevel.Info, $"Exported {name} to {file}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError("Export failed", ex.Message);
        }
    }

    private bool TryLoadImage(string path, out PixelImage? image)
    {
        if (ImageLoader.TryLoad(path, out image, out var error)) return true;
        _dialogs.ShowError("Couldn't load image", $"{Path.GetFileName(path)}: {error}");
        return false;
    }

    // ---- Audio / RTP / output --------------------------------------------------------------

    private void BrowseAudio()
    {
        var file = _dialogs.OpenFile("Choose a banner sound (WAV, about 3 seconds)", WavFilter, GameFolder);
        if (file is not null) BannerAudioPath = file;
    }

    private void UpdateAudioInfo()
    {
        if (string.IsNullOrWhiteSpace(BannerAudioPath))
        {
            AudioInfo = "Silent";
            return;
        }
        var duration = WavFile.GetDuration(BannerAudioPath);
        AudioInfo = duration switch
        {
            null => "Not a readable PCM WAV",
            { } d when d > WavFile.MaxBannerDuration => $"{d.TotalSeconds:0.0}s (Home Menu plays about 3s)",
            { } d => $"{d.TotalSeconds:0.0}s",
        };
    }

    private void BrowseRtp()
    {
        var folder = _dialogs.PickFolder("Select the RTP folder (contains CharSet, ChipSet, Music…)", _settings.LastRtpFolder);
        if (folder is null) return;
        RtpFolder = folder;
        _settings.LastRtpFolder = folder;
        _settings.Save();
    }

    private void BrowseOutput()
    {
        var folder = _dialogs.PickFolder("Choose where built CIAs go (your SD card works too)", OutputFolder);
        if (folder is not null) OutputFolder = folder;
    }

    private void OpenOutputFolder()
    {
        try
        {
            Directory.CreateDirectory(OutputFolder.Trim());
            _dialogs.RevealInExplorer(OutputFolder.Trim());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _dialogs.ShowError("Can't open the output folder", ex.Message);
        }
    }

    // ---- Tools -----------------------------------------------------------------------------

    private void BrowseTool(string what, string filter, Action<string> assign)
    {
        var file = _dialogs.OpenFile($"Locate {what}", filter, ToolLocator.SearchFolders().FirstOrDefault());
        if (file is not null) assign(file);
    }

    private void OpenToolsFolder()
    {
        var folder = ToolLocator.SearchFolders().FirstOrDefault();
        if (folder is null)
        {
            folder = Path.Combine(AppContext.BaseDirectory, "tools");
            Directory.CreateDirectory(folder);
        }
        _dialogs.RevealInExplorer(folder);
    }

    private void SaveToolPaths()
    {
        _settings.Tools.MakeRom = NullIfEmpty(MakeRomPath);
        _settings.Tools.BannerTool = NullIfEmpty(BannerToolPath);
        _settings.Tools.RuntimeElf = NullIfEmpty(RuntimeElfPath);
        _settings.Tools.VxAceElf = NullIfEmpty(VxAceElfPath);
        _settings.Tools.MvElf = NullIfEmpty(MvElfPath);
        _settings.Save();
        RefreshToolStatus();
    }

    private void RefreshToolStatus()
    {
        _resolvedTools = ToolLocator.Resolve(_settings.Tools);
        static string Line(string name, string? path) => File.Exists(path) ? $"✓ {name}: {path}" : $"✗ {name}: not found";
        ToolStatus = string.Join(Environment.NewLine,
            Line("makerom", _resolvedTools.MakeRom),
            Line("bannertool", _resolvedTools.BannerTool),
            Line("EasyRPG Player (RPG Maker 2000/2003)", _resolvedTools.RuntimeElf),
            Line("VxAce3DS runtime (RPG Maker VX Ace)", _resolvedTools.VxAceElf),
            Line("RpgMV3DS runtime (RPG Maker MV)", _resolvedTools.MvElf),
            _resolvedTools.RsfTemplate is { } rsf ? $"✓ custom RSF: {rsf}" : "• RSF: built-in template");
        ToolsReady = !_resolvedTools.MissingToolErrors().Any();
        OnPropertyChanged(nameof(ToolsHeader));
        Revalidate();
    }

    // ---- Validation / build ----------------------------------------------------------------

    private CiaProject? TryCreateProject(List<string> errors)
    {
        if (Game is null)
        {
            errors.Add("Load a game folder.");
            return null;
        }
        if (!TitleIds.TryParse(UniqueIdText, out var uniqueId))
            errors.Add("Unique ID must be a hex number like 0xC1234.");
        if (!Rgb.TryParse(IconBackgroundText, out var iconBackground))
            errors.Add("Icon background must be a colour like #FFFFFF.");

        return new CiaProject
        {
            Game = Game,
            ShortTitle = ShortTitle,
            LongTitle = LongTitle,
            Publisher = Publisher,
            UniqueId = uniqueId,
            ProductCode = ProductCode,
            IconSource = _iconSource,
            IconSourceDescription = IconSourceLabel,
            IconFit = IconFit,
            IconBackground = iconBackground,
            BannerSource = _bannerSource,
            BannerSourceDescription = BannerSourceLabel,
            BannerFit = BannerFit,
            BannerAudioPath = NullIfEmpty(BannerAudioPath),
            BannerMotion = SelectedMotion.Motion,
            PixelArtScaling = PixelArtScaling,
            RtpPath = NullIfEmpty(RtpFolder),
            ExcludeWindowsBinaries = ExcludeWindowsBinaries,
            SystemMode = SystemMode,
            SystemModeExt = SystemModeExt,
            NewOnly = NewOnly,
            SaveRoot = SaveRoot.Trim(),
            ExportPcSaves = ExportPcSaves && PcSaveCount > 0,
            IncludePcSaves = IncludePcSaves && CanIncludePcSaves,
            SdCardPath = NullIfEmpty(SdCardPath),
            OutputPath = OutputPath,
        };
    }

    private void Revalidate()
    {
        UpdateSaveLocation();
        var problems = new List<string>();
        var project = TryCreateProject(problems);
        if (project is not null) problems.AddRange(project.Validate().Where(p => !problems.Contains(p)));
        problems.AddRange(_resolvedTools.MissingToolErrors(Game?.Engine));

        var distinct = problems.Distinct().ToList();
        if (!distinct.SequenceEqual(Problems)) Problems = distinct;
        ValidationSummary = string.Join(Environment.NewLine, distinct.Select(p => "• " + p));
        OnPropertyChanged(nameof(CanBuild));
    }

    private async Task BuildAsync()
    {
        var errors = new List<string>();
        var project = TryCreateProject(errors);
        if (project is null || errors.Count > 0) return;

        IsBuilding = true;
        ShowLog = true;
        StatusText = "Building…";
        _buildCts = new CancellationTokenSource();
        AddLog(BuildLogLevel.Info, "──────── Build started ────────");
        var progress = new Progress<BuildLog>(AddLog);

        try
        {
            var result = await new CiaBuilder(_resolvedTools).BuildAsync(project, progress, _buildCts.Token);
            LastBuiltCia = result.CiaPath;
            StatusText = $"Built {Path.GetFileName(result.CiaPath)} ({CiaBuilder.FormatSize(result.SizeBytes)})";
        }
        catch (OperationCanceledException)
        {
            AddLog(BuildLogLevel.Warning, "Build cancelled.");
            StatusText = "Cancelled";
        }
        catch (Exception ex) when (ex is BuildException or IOException or UnauthorizedAccessException
                                       or InvalidOperationException or Win32Exception)
        {
            AddLog(BuildLogLevel.Error, ex.Message);
            StatusText = "Build failed (see log)";
        }
        catch (Exception ex)
        {
            // Anything unexpected: report it in the log instead of taking the whole app down.
            AddLog(BuildLogLevel.Error, "Unexpected error: " + ex);
            StatusText = "Build failed (see log)";
        }
        finally
        {
            IsBuilding = false;
            _buildCts.Dispose();
            _buildCts = null;
        }
    }

    private void AddLog(BuildLog entry)
    {
        LogEntries.Add(entry);
        if (entry.Level == BuildLogLevel.Error) ShowLog = true;
    }

    private void AddLog(BuildLogLevel level, string message) => AddLog(new BuildLog(level, message));

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
