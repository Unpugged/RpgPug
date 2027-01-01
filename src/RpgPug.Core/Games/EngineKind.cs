namespace RpgPug.Core.Games;

public enum EngineKind
{
    Unknown,
    Rpg2k,   // RPG Maker 2000 / 2003 (EasyRPG Player handles both)
    Xp,
    Vx,
    VxAce,
    Mv,
    Mz,
}

public static class EngineKindExtensions
{
    public static string DisplayName(this EngineKind kind) => kind switch
    {
        EngineKind.Rpg2k => "RPG Maker 2000/2003",
        EngineKind.Xp => "RPG Maker XP",
        EngineKind.Vx => "RPG Maker VX",
        EngineKind.VxAce => "RPG Maker VX Ace",
        EngineKind.Mv => "RPG Maker MV",
        EngineKind.Mz => "RPG Maker MZ",
        _ => "Unknown",
    };

    /// <summary>Whether a 3DS runtime exists that this tool can package the engine with.</summary>
    public static bool IsSupported(this EngineKind kind) => kind is EngineKind.Rpg2k or EngineKind.VxAce or EngineKind.Mv;

    public static string SupportSummary(this EngineKind kind) => kind switch
    {
        EngineKind.Rpg2k => "Supported: runs on EasyRPG Player for 3DS.",
        EngineKind.VxAce => "Supported: runs on the VxAce3DS runtime (New 3DS strongly recommended).",
        EngineKind.Xp or EngineKind.Vx =>
            "Not supported yet: needs an RGSS (Ruby) runtime for 3DS, which so far only covers VX Ace.",
        EngineKind.Mv =>
            "Experimental: runs on the RpgMV3DS runtime, which is still in early development (New 3DS only).",
        EngineKind.Mz =>
            "Not supported yet: MZ needs its own version of the RpgMV3DS runtime.",
        _ => "No RPG Maker game found in this folder.",
    };
}
