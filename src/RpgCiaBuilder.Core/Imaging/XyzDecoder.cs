using System.IO.Compression;

namespace RpgCiaBuilder.Core.Imaging;

/// <summary>
/// Decoder for RPG Maker 2000's XYZ format: "XYZ1", uint16 width, uint16 height, then a zlib
/// stream holding a 256-colour RGB palette (768 bytes) followed by one palette index per pixel.
/// </summary>
public static class XyzDecoder
{
    public static PixelImage Decode(byte[] data)
    {
        if (data.Length < 8 || data[0] != 'X' || data[1] != 'Y' || data[2] != 'Z' || data[3] != '1')
            throw new InvalidDataException("Not an XYZ image (missing XYZ1 header).");

        int width = BitConverter.ToUInt16(data, 4);
        int height = BitConverter.ToUInt16(data, 6);
        if (width == 0 || height == 0) throw new InvalidDataException("XYZ image has zero size.");

        var raw = new byte[768 + width * height];
        try
        {
            using var z = new ZLibStream(new MemoryStream(data, 8, data.Length - 8), CompressionMode.Decompress);
            z.ReadExactly(raw);
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException("XYZ image data is truncated.");
        }

        var image = new PixelImage(width, height);
        var px = image.Pixels;
        for (int i = 0; i < width * height; i++)
        {
            int p = raw[768 + i] * 3;
            px[i * 4] = raw[p + 2];     // B
            px[i * 4 + 1] = raw[p + 1]; // G
            px[i * 4 + 2] = raw[p];     // R
            px[i * 4 + 3] = 255;
        }
        return image;
    }
}
