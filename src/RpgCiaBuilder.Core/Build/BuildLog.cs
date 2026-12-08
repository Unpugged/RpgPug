namespace RpgCiaBuilder.Core.Build;

public enum BuildLogLevel
{
    Info,
    Tool,
    Warning,
    Error,
    Success,
}

public sealed record BuildLog(BuildLogLevel Level, string Message)
{
    public DateTime Time { get; } = DateTime.Now;
}

/// <param name="SavePathOnSd">Where the game will keep its saves on the 3DS (sdmc:/…).</param>
/// <param name="SaveExport">What happened to the PC saves, or null if none were exported.</param>
public sealed record BuildResult(string CiaPath, long SizeBytes, string SavePathOnSd, SaveExportResult? SaveExport);

/// <summary>A build failure with a message meant for the user.</summary>
public sealed class BuildException(string message) : Exception(message);
