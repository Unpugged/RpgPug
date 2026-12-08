namespace RpgCiaBuilder.Core.Build;

/// <summary>
/// Memory layouts for the two hardware generations. One CIA serves every model: original 3DS/3DS XL/2DS use
/// <see cref="SystemMode"/>, New 3DS/New 3DS XL/New 2DS XL use <see cref="SystemModeExt"/> and ignore the other.
/// 124MB is the most a retail New 3DS gives: makerom's "178MB" mode only exists on dev units (retail ones boot to a black screen).
/// (3DS vs 3DS XL is the same hardware with bigger screens, so there's nothing to distinguish there.)
/// </summary>
/// <para><see cref="NewOnly"/> marks the CIA as a New 3DS title (NCCH platform "Snake"). Home Menu runs CTR-platform titles in
/// Old 3DS memory (64MB) even on a New 3DS; a Snake title gets its New 3DS mode (124MB). Such a CIA won't start on an original 3DS.</para>
public sealed record TargetPreset(string Id, string Name, string SystemMode, string SystemModeExt, string Description, bool NewOnly = false)
{
    public static readonly TargetPreset AllModels = new("all", "All models (recommended)", "64MB", "124MB",
        "Standard memory on every 3DS. Fine for almost all 2000/2003 games.");

    public static readonly TargetPreset OldBoost = new("old-boost", "Big game: original 3DS memory boost", "96MB", "124MB",
        "Gives the game 96MB on original models. The Home button may not work while it runs.");

    public static readonly TargetPreset New3ds = new("new3ds", "New 3DS only: full 124MB", "64MB", "124MB",
        "Marks the game New 3DS-only so it really gets 124MB. It will not start on an original 3DS/2DS.", NewOnly: true);

    /// <summary>Sentinel for "pick the memory modes yourself"; never matched against modes.</summary>
    public static readonly TargetPreset Custom = new("custom", "Custom", "", "",
        "Choose the memory mode for each hardware generation yourself.");

    public static IReadOnlyList<TargetPreset> Presets { get; } = [AllModels, OldBoost, New3ds];

    /// <summary>Presets plus <see cref="Custom"/>, for a picker.</summary>
    public static IReadOnlyList<TargetPreset> Choices { get; } = [AllModels, OldBoost, New3ds, Custom];

    public static TargetPreset? FromId(string id) =>
        Presets.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public override string ToString() => Name;
}
