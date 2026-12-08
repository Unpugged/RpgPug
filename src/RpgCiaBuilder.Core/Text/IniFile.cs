using System.Text;

namespace RpgCiaBuilder.Core.Text;

public static class TextDecoding
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    static TextDecoding() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static Encoding ShiftJis => Encoding.GetEncoding(932);

    /// <summary>
    /// RPG Maker config files have no declared encoding. Most are ASCII/UTF-8 or Shift-JIS
    /// (Japanese releases), so try strict UTF-8 first and fall back to Shift-JIS.
    /// </summary>
    public static string Decode(byte[] bytes)
    {
        int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        try
        {
            return StrictUtf8.GetString(bytes, start, bytes.Length - start);
        }
        catch (DecoderFallbackException)
        {
            return ShiftJis.GetString(bytes);
        }
    }
}

public static class IniFile
{
    /// <summary>Reads one value from an INI file; returns null if the file, section or key is missing or empty.</summary>
    public static string? ReadValue(string path, string section, string key)
    {
        if (!File.Exists(path)) return null;

        string text;
        try { text = TextDecoding.Decode(File.ReadAllBytes(path)); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }

        bool inSection = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;

            if (line[0] == '[')
            {
                int end = line.IndexOf(']');
                inSection = end > 1 && line[1..end].Trim().Equals(section, StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inSection) continue;

            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            if (line[..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                var value = line[(eq + 1)..].Trim();
                return value.Length == 0 ? null : value;
            }
        }
        return null;
    }
}
