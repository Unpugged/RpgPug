using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RpgCiaBuilder.Core.Imaging;

/// <summary>A 32-bit BGRA image with straight (non-premultiplied) alpha. Safe to share across threads.</summary>
public sealed class PixelImage
{
    public PixelImage(int width, int height, byte[]? pixels = null)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Image dimensions must be positive.");
        Width = width;
        Height = height;
        Pixels = pixels ?? new byte[width * height * 4];
        if (Pixels.Length != width * height * 4)
            throw new ArgumentException("Pixel buffer size does not match the dimensions.", nameof(pixels));
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }
    public int Stride => Width * 4;

    public PixelImage Clone() => new(Width, Height, (byte[])Pixels.Clone());

    public static PixelImage FromBitmapSource(BitmapSource source)
    {
        BitmapSource bgra = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var image = new PixelImage(bgra.PixelWidth, bgra.PixelHeight);
        bgra.CopyPixels(image.Pixels, image.Stride, 0);
        return image;
    }

    /// <summary>A frozen WPF bitmap (usable from any thread, e.g. bound to an Image in the UI).</summary>
    public BitmapSource ToBitmapSource()
    {
        var bitmap = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, Pixels, Stride);
        bitmap.Freeze();
        return bitmap;
    }

    public void SavePng(string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(ToBitmapSource()));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>Vertical gradient, used as a placeholder when a game has no usable image.</summary>
    public static PixelImage Gradient(int width, int height, Rgb top, Rgb bottom)
    {
        var image = new PixelImage(width, height);
        for (int y = 0; y < height; y++)
        {
            float t = height == 1 ? 0 : y / (float)(height - 1);
            byte r = (byte)(top.R + (bottom.R - top.R) * t);
            byte g = (byte)(top.G + (bottom.G - top.G) * t);
            byte b = (byte)(top.B + (bottom.B - top.B) * t);
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                image.Pixels[i] = b;
                image.Pixels[i + 1] = g;
                image.Pixels[i + 2] = r;
                image.Pixels[i + 3] = 255;
            }
        }
        return image;
    }
}

/// <summary>An opaque colour, written as #RRGGBB.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Black => new(0, 0, 0);
    public static Rgb White => new(255, 255, 255);

    public static bool TryParse(string? text, out Rgb color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var hex = text.Trim().TrimStart('#');
        if (hex.Length != 6 || !uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var v))
            return false;
        color = new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
}
