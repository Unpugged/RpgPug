using System.Globalization;
using System.Text;

namespace RpgCiaBuilder.Core.Build;

/// <summary>Unique-ID / product-code helpers. Homebrew titles use unique IDs 0x00300–0xF7FFF.</summary>
public static class TitleIds
{
    public const uint MinUniqueId = 0x00300;
    public const uint MaxUniqueId = 0xF7FFF;

    // Generated IDs land in 0xC0000–0xEFFFF, away from the low range popular homebrew tends to use.
    private const uint GeneratedBase = 0xC0000;
    private const uint GeneratedRange = 0x30000;

    /// <summary>Stable ID derived from the title, so rebuilding the same game updates it instead of duplicating it.</summary>
    public static uint FromTitle(string title)
    {
        uint hash = 2166136261; // FNV-1a
        foreach (char c in title.Trim().ToLowerInvariant())
        {
            hash ^= c;
            hash *= 16777619;
        }
        return GeneratedBase + hash % GeneratedRange;
    }

    public static uint Random() => GeneratedBase + (uint)System.Random.Shared.Next((int)GeneratedRange);

    public static bool IsValid(uint id) => id is >= MinUniqueId and <= MaxUniqueId;

    public static string Format(uint id) => $"0x{id:X5}";

    public static bool TryParse(string? text, out uint id)
    {
        id = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return s.Length is > 0 and <= 8 && uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id);
    }

    public static string ProductCodeFromTitle(string title)
    {
        var letters = new string(title.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).Take(4).ToArray());
        return "CTR-P-" + letters.PadRight(4, 'X');
    }

    public static bool IsValidProductCode(string? code) =>
        !string.IsNullOrEmpty(code) && code.Length <= 16 && code.All(c => c is >= '!' and <= '~');

    /// <summary>The 8-character ASCII process name stored in the exheader.</summary>
    public static string CodeName(string title)
    {
        var sb = new StringBuilder();
        foreach (char c in title)
        {
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(c);
            if (sb.Length == 8) break;
        }
        return sb.Length == 0 ? "RPGGAME" : sb.ToString();
    }
}
