using System.Windows.Media.Imaging;

namespace RpgCiaBuilder.Core.Imaging;

public static class ImageLoader
{
    public const string OpenFileFilter =
        "Images and programs|*.png;*.bmp;*.xyz;*.jpg;*.jpeg;*.gif;*.ico;*.exe|All files|*.*";

    /// <summary>Loads PNG/BMP/JPG/GIF/ICO, RPG Maker 2000 XYZ, or the icon of an .exe/.dll.</summary>
    public static PixelImage Load(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        switch (ext)
        {
            case ".xyz":
                return XyzDecoder.Decode(File.ReadAllBytes(path));
            case ".exe":
            case ".dll":
                return ExeIconExtractor.Extract(path)
                    ?? throw new InvalidDataException($"{Path.GetFileName(path)} contains no icon.");
        }

        using var stream = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(stream,
            BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.OnLoad);
        BitmapSource frame = ext == ".ico"
            ? decoder.Frames.OrderByDescending(f => f.PixelWidth).First()
            : decoder.Frames[0];
        return PixelImage.FromBitmapSource(frame);
    }

    public static bool TryLoad(string path, out PixelImage? image, out string? error)
    {
        try
        {
            image = Load(path);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException
                                       or UnauthorizedAccessException or FileFormatException or ArgumentException)
        {
            image = null;
            error = ex.Message;
            return false;
        }
    }
}
