using System.Text.Json;
using System.Text.Json.Serialization;

namespace RpgCiaBuilder.Core.Build;

/// <summary>Settings shared by the GUI and CLI, stored in %APPDATA%\RpgCiaBuilder\settings.json.</summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public ToolPaths Tools { get; set; } = new();
    public string? LastGameFolder { get; set; }
    public string? LastOutputFolder { get; set; }
    /// <summary>Where built CIAs go. Null: <see cref="CiaProject.DefaultOutputFolder"/>.</summary>
    public string? OutputFolder { get; set; }

    /// <summary>The folder CIAs are built into: the user's choice, else the default "outputs" folder.</summary>
    [JsonIgnore]
    public string EffectiveOutputFolder =>
        string.IsNullOrWhiteSpace(OutputFolder) ? CiaProject.DefaultOutputFolder : OutputFolder;
    public string? LastRtpFolder { get; set; }
    public string SaveRoot { get; set; } = SaveData.DefaultSaveRoot;
    public string? SdCardPath { get; set; }

    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RpgCiaBuilder", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A corrupt or unreadable settings file shouldn't stop the tool; start fresh.
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not worth interrupting the user over.
        }
    }
}
