namespace RpgCiaBuilder.Core.Imaging;

public static class Resampler
{
    /// <summary>
    /// Resizes an image. With <paramref name="pixelArt"/>, the image is first upscaled by a whole-number
    /// factor with nearest neighbour and then smoothly reduced to the target ("sharp bilinear"),
    /// so a 32px sprite icon becomes a crisp 48px one instead of an uneven or blurry one.
    /// </summary>
    public static PixelImage Resize(PixelImage source, int width, int height, bool pixelArt)
    {
        if (width == source.Width && height == source.Height) return source.Clone();

        if (pixelArt)
        {
            int k = (int)Math.Ceiling(Math.Max((double)width / source.Width, (double)height / source.Height));
            if (k > 1)
            {
                var pre = Nearest(source, source.Width * k, source.Height * k);
                return pre.Width == width && pre.Height == height ? pre : Smooth(pre, width, height);
            }
        }
        return Smooth(source, width, height);
    }

    public static PixelImage Nearest(PixelImage source, int width, int height)
    {
        var result = new PixelImage(width, height);
        var src = source.Pixels;
        var dst = result.Pixels;
        for (int y = 0; y < height; y++)
        {
            int sy = (int)((y + 0.5) * source.Height / height);
            for (int x = 0; x < width; x++)
            {
                int sx = (int)((x + 0.5) * source.Width / width);
                Buffer.BlockCopy(src, (sy * source.Width + sx) * 4, dst, (y * width + x) * 4, 4);
            }
        }
        return result;
    }

    /// <summary>
    /// Separable tent filter whose width grows with the reduction factor: bilinear when enlarging,
    /// area-averaging when shrinking. Works on premultiplied alpha to avoid dark fringes.
    /// </summary>
    public static PixelImage Smooth(PixelImage source, int width, int height)
    {
        int sw = source.Width, sh = source.Height;
        var p = source.Pixels;

        var pre = new float[sw * sh * 4];
        for (int i = 0; i < sw * sh; i++)
        {
            float a = p[i * 4 + 3] / 255f;
            pre[i * 4] = p[i * 4] * a;
            pre[i * 4 + 1] = p[i * 4 + 1] * a;
            pre[i * 4 + 2] = p[i * 4 + 2] * a;
            pre[i * 4 + 3] = p[i * 4 + 3];
        }

        // Horizontal pass: sw x sh -> width x sh
        var (hStart, hWeights) = Weights(sw, width);
        var tmp = new float[width * sh * 4];
        for (int y = 0; y < sh; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float b = 0, g = 0, r = 0, a = 0;
                var w = hWeights[x];
                for (int k = 0; k < w.Length; k++)
                {
                    int sx = Math.Clamp(hStart[x] + k, 0, sw - 1);
                    int si = (y * sw + sx) * 4;
                    b += pre[si] * w[k];
                    g += pre[si + 1] * w[k];
                    r += pre[si + 2] * w[k];
                    a += pre[si + 3] * w[k];
                }
                int ti = (y * width + x) * 4;
                tmp[ti] = b; tmp[ti + 1] = g; tmp[ti + 2] = r; tmp[ti + 3] = a;
            }
        }

        // Vertical pass: width x sh -> width x height, then un-premultiply
        var (vStart, vWeights) = Weights(sh, height);
        var result = new PixelImage(width, height);
        var dst = result.Pixels;
        for (int y = 0; y < height; y++)
        {
            var w = vWeights[y];
            for (int x = 0; x < width; x++)
            {
                float b = 0, g = 0, r = 0, a = 0;
                for (int k = 0; k < w.Length; k++)
                {
                    int sy = Math.Clamp(vStart[y] + k, 0, sh - 1);
                    int ti = (sy * width + x) * 4;
                    b += tmp[ti] * w[k];
                    g += tmp[ti + 1] * w[k];
                    r += tmp[ti + 2] * w[k];
                    a += tmp[ti + 3] * w[k];
                }
                int di = (y * width + x) * 4;
                a = Math.Clamp(a, 0, 255);
                if (a <= 0.5f) continue; // fully transparent: leave zeros
                float inv = 255f / a;
                dst[di] = (byte)Math.Clamp(b * inv + 0.5f, 0, 255);
                dst[di + 1] = (byte)Math.Clamp(g * inv + 0.5f, 0, 255);
                dst[di + 2] = (byte)Math.Clamp(r * inv + 0.5f, 0, 255);
                dst[di + 3] = (byte)(a + 0.5f);
            }
        }
        return result;
    }

    private static (int[] Start, float[][] Weights) Weights(int srcLen, int dstLen)
    {
        double scale = (double)srcLen / dstLen;
        double support = Math.Max(1.0, scale);
        var starts = new int[dstLen];
        var weights = new float[dstLen][];

        for (int i = 0; i < dstLen; i++)
        {
            double center = (i + 0.5) * scale;
            int left = (int)Math.Floor(center - support);
            int right = (int)Math.Ceiling(center + support);
            var w = new float[right - left + 1];
            double sum = 0;
            for (int j = left; j <= right; j++)
            {
                double v = Math.Max(0, 1 - Math.Abs(j + 0.5 - center) / support);
                w[j - left] = (float)v;
                sum += v;
            }
            if (sum <= 0)
            {
                starts[i] = Math.Clamp((int)center, 0, srcLen - 1);
                weights[i] = [1f];
                continue;
            }
            for (int k = 0; k < w.Length; k++) w[k] = (float)(w[k] / sum);
            starts[i] = left;
            weights[i] = w;
        }
        return (starts, weights);
    }
}
