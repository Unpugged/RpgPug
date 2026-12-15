using System.Reflection;
using System.Text.Json;
using RpgPug.Core.Imaging;

namespace RpgPug.Core.Build;

/// <summary>How the banner moves on the HOME Menu's top screen.</summary>
public enum BannerMotion
{
    /// <summary>A flat picture (bannertool's own banner, as before).</summary>
    Still,
    /// <summary>The picture on a card that floats and tilts gently, in 3D.</summary>
    Sway,
    /// <summary>The card holds still, then turns once around, like the GBA Virtual Console cartridges.</summary>
    Spin,
}

public static class BannerMotionExtensions
{
    public static string DisplayName(this BannerMotion motion) => motion switch
    {
        BannerMotion.Sway => "Sway",
        BannerMotion.Spin => "Spin",
        _ => "Still",
    };

    public static string Description(this BannerMotion motion) => motion switch
    {
        BannerMotion.Sway => "The picture floats and tilts gently, in 3D.",
        BannerMotion.Spin => "The picture waits, then turns once around (picture on both sides).",
        _ => "A flat picture, as most homebrew has.",
    };
}

/// <summary>One keyframe of a template's animation: the card's tilt (radians) and how far it rises (scene units, 10 px each).</summary>
public readonly record struct BannerKey(double Frame, double Pitch, double Yaw, double Rise);

/// <summary>
/// A moving-banner template: a CGFX scene (a card that carries the banner picture, plus its looping animation) made by
/// tools/banner/make_templates.py. Building a banner only swaps the 256×128 picture inside it, so nothing about the
/// model can change between games.
/// </summary>
public sealed class BannerTemplate
{
    /// <summary>The HOME Menu refuses banner scenes bigger than this.</summary>
    public const int MaxCgfxBytes = 0x80000;

    private readonly byte[] _cgfx;
    private readonly int _textureOffset;
    private readonly uint _markerCrc;

    private BannerTemplate(BannerMotion motion, byte[] cgfx, TemplateInfo info)
    {
        if (info.Texture.Width != ImageComposer.BannerWidth || info.Texture.Height != ImageComposer.BannerHeight ||
            info.Texture.Format != "RGB8")
            throw new InvalidDataException($"The {motion} banner template has an unexpected picture format.");
        int length = info.Texture.Width * info.Texture.Height * 3;
        if (info.Texture.Offset < 0 || info.Texture.Offset + length > cgfx.Length)
            throw new InvalidDataException($"The {motion} banner template's picture is outside the file.");

        Motion = motion;
        _cgfx = cgfx;
        _textureOffset = info.Texture.Offset;
        _markerCrc = info.Texture.MarkerCrc32;
        Frames = info.Frames;
        Fps = info.Fps;
        Keys = info.Keys.Select(k => new BannerKey(k[0], k[1], k[2], k[3])).ToArray();
    }

    public BannerMotion Motion { get; }

    /// <summary>Length of one loop, in frames.</summary>
    public int Frames { get; }

    public double Fps { get; }

    public IReadOnlyList<BannerKey> Keys { get; }

    /// <summary>Whether this copy of RpgPug carries the template for <paramref name="motion"/>.</summary>
    public static bool IsAvailable(BannerMotion motion) =>
        motion == BannerMotion.Still ||
        (Assembly.GetManifestResourceInfo(ResourceName(motion, "cgfx")) is not null &&
         Assembly.GetManifestResourceInfo(ResourceName(motion, "json")) is not null);

    public static BannerTemplate Load(BannerMotion motion)
    {
        if (motion == BannerMotion.Still) throw new ArgumentException("A still banner has no template.", nameof(motion));
        byte[] cgfx = ReadResource(ResourceName(motion, "cgfx"));
        var info = JsonSerializer.Deserialize<TemplateInfo>(ReadResource(ResourceName(motion, "json")), JsonOptions)
                   ?? throw new InvalidDataException($"The {motion} banner template's description is empty.");
        return new BannerTemplate(motion, cgfx, info);
    }

    /// <summary>The template's CGFX with <paramref name="banner"/> (256×128) as the card's picture.</summary>
    public byte[] Build(PixelImage banner)
    {
        if (banner.Width != ImageComposer.BannerWidth || banner.Height != ImageComposer.BannerHeight)
            throw new ArgumentException($"The banner must be {ImageComposer.BannerWidth}×{ImageComposer.BannerHeight}.", nameof(banner));

        var picture = _cgfx.AsSpan(_textureOffset, banner.Width * banner.Height * 3);
        if (Crc32(picture) != _markerCrc)
            throw new InvalidDataException($"The {Motion} banner template doesn't match its description; rebuild it with make_templates.py.");

        byte[] result = (byte[])_cgfx.Clone();
        Swizzle(banner).CopyTo(result, _textureOffset);
        return result;
    }

    /// <summary>Where the card is at <paramref name="frame"/> (any number; the animation loops), as the 3DS interpolates it.</summary>
    public BannerKey Sample(double frame)
    {
        frame %= Frames;
        if (frame < 0) frame += Frames;
        if (frame <= Keys[0].Frame) return Keys[0];
        for (int i = 1; i < Keys.Count; i++)
        {
            var (a, b) = (Keys[i - 1], Keys[i]);
            if (frame > b.Frame) continue;
            double t = (frame - a.Frame) / (b.Frame - a.Frame);
            return new BannerKey(frame, a.Pitch + (b.Pitch - a.Pitch) * t, a.Yaw + (b.Yaw - a.Yaw) * t, a.Rise + (b.Rise - a.Rise) * t);
        }
        return Keys[^1];
    }

    /// <summary>
    /// The picture in the 3DS GPU's layout for an RGB8 texture: rows bottom-up, 8×8 tiles left to right, pixels inside a
    /// tile in Morton (Z) order, and each pixel stored as B, G, R.
    /// </summary>
    public static byte[] Swizzle(PixelImage image)
    {
        if (image.Width % 8 != 0 || image.Height % 8 != 0)
            throw new ArgumentException("Texture sides must be multiples of 8.", nameof(image));

        byte[] output = new byte[image.Width * image.Height * 3];
        byte[] src = image.Pixels;
        int o = 0;
        for (int ty = 0; ty < image.Height / 8; ty++)
        {
            for (int tx = 0; tx < image.Width / 8; tx++)
            {
                for (int i = 0; i < 64; i++)
                {
                    // De-interleave the Morton index: x takes bits 0, 2, 4 and y takes bits 1, 3, 5.
                    int x = (i & 1) | ((i >> 1) & 2) | ((i >> 2) & 4);
                    int y = ((i >> 1) & 1) | ((i >> 2) & 2) | ((i >> 3) & 4);
                    int row = image.Height - 1 - (ty * 8 + y);       // bottom-up
                    int s = (row * image.Width + tx * 8 + x) * 4;    // BGRA
                    output[o++] = src[s];
                    output[o++] = src[s + 1];
                    output[o++] = src[s + 2];
                }
            }
        }
        return output;
    }

    /// <summary>CRC-32 as zlib computes it (reflected, polynomial 0xEDB88320).</summary>
    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++) crc = (crc >> 1) ^ (0xEDB88320 & (0u - (crc & 1)));
        }
        return ~crc;
    }

    private static Assembly Assembly => typeof(BannerTemplate).Assembly;

    private static string ResourceName(BannerMotion motion, string extension) =>
        $"RpgPug.Core.Banners.{motion.ToString().ToLowerInvariant()}.{extension}";

    private static byte[] ReadResource(string name)
    {
        using var stream = Assembly.GetManifestResourceStream(name)
                           ?? throw new FileNotFoundException($"This copy of RpgPug has no {name} banner template.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private sealed record TemplateInfo(TextureInfo Texture, int Frames, double Fps, double[][] Keys);

    private sealed record TextureInfo(int Offset, int Width, int Height, string Format, uint MarkerCrc32);
}
