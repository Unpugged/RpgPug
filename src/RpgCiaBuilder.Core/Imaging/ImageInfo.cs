using System.Buffers.Binary;

namespace RpgCiaBuilder.Core.Imaging;

/// <summary>Reads image dimensions from the file header only, without decoding (fast enough for whole folders).</summary>
public static class ImageInfo
{
    /// <summary>How many leading bytes <see cref="TryReadSize(ReadOnlySpan{byte}, out int, out int)"/> needs.</summary>
    public const int HeaderBytes = 26;

    public static bool TryReadSize(string path, out int width, out int height)
    {
        width = height = 0;
        Span<byte> h = stackalloc byte[HeaderBytes];
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.ReadAtLeast(h, h.Length, throwOnEndOfStream: false) < h.Length) return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        return TryReadSize(h, out width, out height);
    }

    /// <summary>Dimensions from the first <see cref="HeaderBytes"/> bytes of a PNG, BMP or XYZ file.</summary>
    public static bool TryReadSize(ReadOnlySpan<byte> h, out int width, out int height)
    {
        width = height = 0;
        if (h.Length < HeaderBytes) return false;

        // PNG: signature, then IHDR with big-endian width/height at 16/20. Require IHDR first:
        // variants such as Apple's CgBI put another chunk there, and reading it as a size gives garbage.
        if (h[0] == 0x89 && h[1] == 'P' && h[2] == 'N' && h[3] == 'G')
        {
            if (h[12] != 'I' || h[13] != 'H' || h[14] != 'D' || h[15] != 'R') return false;
            width = BinaryPrimitives.ReadInt32BigEndian(h[16..]);
            height = BinaryPrimitives.ReadInt32BigEndian(h[20..]);
        }
        // BMP: "BM", BITMAPINFOHEADER width/height at 18/22 (height negative for top-down)
        else if (h[0] == 'B' && h[1] == 'M')
        {
            width = BinaryPrimitives.ReadInt32LittleEndian(h[18..]);
            height = Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(h[22..]));
        }
        // XYZ (RPG Maker 2000): "XYZ1", uint16 width/height
        else if (h[0] == 'X' && h[1] == 'Y' && h[2] == 'Z' && h[3] == '1')
        {
            width = BinaryPrimitives.ReadUInt16LittleEndian(h[4..]);
            height = BinaryPrimitives.ReadUInt16LittleEndian(h[6..]);
        }
        // Anything this large is a misread header, not a real image.
        if (width is <= 0 or > 32768 || height is <= 0 or > 32768)
        {
            width = height = 0;
            return false;
        }
        return true;
    }
}
