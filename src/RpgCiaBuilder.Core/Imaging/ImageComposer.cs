namespace RpgCiaBuilder.Core.Imaging;

public enum FitMode
{
    /// <summary>Scale to cover the whole canvas, cropping the overflow (centered).</summary>
    Fill,
    /// <summary>Scale to fit entirely inside the canvas, padding with the background.</summary>
    Fit,
    /// <summary>Scale to exactly the canvas size, ignoring aspect ratio.</summary>
    Stretch,
}

public static class ImageComposer
{
    public const int IconSize = 48;
    public const int BannerWidth = 256;
    public const int BannerHeight = 128;

    /// <summary>Scales <paramref name="source"/> onto a canvas of the given size.</summary>
    /// <param name="background">Canvas colour; null leaves uncovered areas transparent.</param>
    public static PixelImage Compose(PixelImage source, int width, int height, FitMode mode, bool pixelArt, Rgb? background)
    {
        int w, h;
        if (mode == FitMode.Stretch)
        {
            (w, h) = (width, height);
        }
        else
        {
            double sx = (double)width / source.Width;
            double sy = (double)height / source.Height;
            double s = mode == FitMode.Fit ? Math.Min(sx, sy) : Math.Max(sx, sy);
            w = Math.Max(1, (int)Math.Round(source.Width * s));
            h = Math.Max(1, (int)Math.Round(source.Height * s));
        }

        var scaled = Resampler.Resize(source, w, h, pixelArt);
        var canvas = new PixelImage(width, height);
        var dst = canvas.Pixels;

        if (background is Rgb bg)
        {
            for (int i = 0; i < dst.Length; i += 4)
            {
                dst[i] = bg.B;
                dst[i + 1] = bg.G;
                dst[i + 2] = bg.R;
                dst[i + 3] = 255;
            }
        }

        int ox = (width - w) / 2, oy = (height - h) / 2;
        var src = scaled.Pixels;
        for (int y = 0; y < height; y++)
        {
            int sy = y - oy;
            if (sy < 0 || sy >= h) continue;
            for (int x = 0; x < width; x++)
            {
                int sx = x - ox;
                if (sx < 0 || sx >= w) continue;
                BlendOver(dst, (y * width + x) * 4, src, (sy * w + sx) * 4);
            }
        }
        return canvas;
    }

    private static void BlendOver(byte[] dst, int di, byte[] src, int si)
    {
        int a = src[si + 3];
        if (a == 0) return;
        if (a == 255)
        {
            dst[di] = src[si];
            dst[di + 1] = src[si + 1];
            dst[di + 2] = src[si + 2];
            dst[di + 3] = 255;
            return;
        }

        float fa = a / 255f;
        float fd = dst[di + 3] / 255f * (1 - fa);
        float outA = fa + fd;
        for (int c = 0; c < 3; c++)
            dst[di + c] = (byte)Math.Clamp((src[si + c] * fa + dst[di + c] * fd) / outA + 0.5f, 0, 255);
        dst[di + 3] = (byte)Math.Clamp(outA * 255 + 0.5f, 0, 255);
    }
}
