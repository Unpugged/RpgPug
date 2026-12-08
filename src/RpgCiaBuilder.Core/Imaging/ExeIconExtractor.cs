using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace RpgCiaBuilder.Core.Imaging;

/// <summary>
/// Pulls the main icon out of a Windows executable at its largest native size, so a 32×32 RPG_RT.exe
/// icon is upscaled by our own (pixel-art aware) resampler instead of by Windows.
/// </summary>
public static class ExeIconExtractor
{
    private static readonly IntPtr RT_ICON = 3;
    private static readonly IntPtr RT_GROUP_ICON = 14;
    private const uint LOAD_LIBRARY_AS_DATAFILE = 0x02;
    private const uint LOAD_LIBRARY_AS_IMAGE_RESOURCE = 0x20;

    public static PixelImage? Extract(string exePath)
    {
        IntPtr module = LoadLibraryExW(exePath, IntPtr.Zero, LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE);
        if (module == IntPtr.Zero) return null;
        try
        {
            // The first RT_GROUP_ICON is the one Explorer shows.
            byte[]? group = null;
            EnumResNameProc callback = (h, _, name, _) =>
            {
                group = ReadResource(h, name, RT_GROUP_ICON);
                return false; // stop after the first group
            };
            EnumResourceNamesW(module, RT_GROUP_ICON, callback, IntPtr.Zero);
            GC.KeepAlive(callback);
            if (group is null || group.Length < 6) return null;

            // GRPICONDIR: reserved, type, count, then 14-byte GRPICONDIRENTRYs.
            int count = BitConverter.ToUInt16(group, 4);
            int bestId = -1, bestW = 0, bestH = 0, bestBpp = 0;
            for (int i = 0; i < count; i++)
            {
                int off = 6 + i * 14;
                if (off + 14 > group.Length) break;
                int w = group[off] == 0 ? 256 : group[off];
                int h = group[off + 1] == 0 ? 256 : group[off + 1];
                int bpp = BitConverter.ToUInt16(group, off + 6);
                int id = BitConverter.ToUInt16(group, off + 12);
                if (w > bestW || (w == bestW && bpp > bestBpp))
                {
                    (bestId, bestW, bestH, bestBpp) = (id, w, h, bpp);
                }
            }
            if (bestId < 0) return null;

            var data = ReadResource(module, bestId, RT_ICON);
            return data is null ? null : DecodeIconImage(data, bestW, bestH);
        }
        finally
        {
            FreeLibrary(module);
        }
    }

    private static PixelImage? DecodeIconImage(byte[] data, int width, int height)
    {
        // Vista-style 256px icons are stored as plain PNG.
        if (data.Length > 8 && data[0] == 0x89 && data[1] == (byte)'P' && data[2] == (byte)'N' && data[3] == (byte)'G')
        {
            var decoder = new PngBitmapDecoder(new MemoryStream(data), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            return PixelImage.FromBitmapSource(decoder.Frames[0]);
        }

        // Classic DIB icon (with AND mask): let Windows build an HICON, then convert it with alpha.
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            IntPtr hIcon = CreateIconFromResourceEx(pin.AddrOfPinnedObject(), (uint)data.Length, true, 0x00030000, width, height, 0);
            if (hIcon == IntPtr.Zero) return null;
            try
            {
                var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                    hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                return PixelImage.FromBitmapSource(source);
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }
        finally
        {
            pin.Free();
        }
    }

    private static byte[]? ReadResource(IntPtr module, IntPtr name, IntPtr type)
    {
        IntPtr res = FindResourceW(module, name, type);
        if (res == IntPtr.Zero) return null;
        uint size = SizeofResource(module, res);
        IntPtr handle = LoadResource(module, res);
        if (handle == IntPtr.Zero || size == 0) return null;
        IntPtr ptr = LockResource(handle);
        if (ptr == IntPtr.Zero) return null;
        var buffer = new byte[size];
        Marshal.Copy(ptr, buffer, 0, (int)size);
        return buffer;
    }

    private delegate bool EnumResNameProc(IntPtr hModule, IntPtr type, IntPtr name, IntPtr param);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeLibrary(IntPtr module);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumResourceNamesW(IntPtr module, IntPtr type, EnumResNameProc callback, IntPtr param);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindResourceW(IntPtr module, IntPtr name, IntPtr type);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LoadResource(IntPtr module, IntPtr resInfo);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LockResource(IntPtr resData);

    [DllImport("kernel32.dll")]
    private static extern uint SizeofResource(IntPtr module, IntPtr resInfo);

    [DllImport("user32.dll")]
    private static extern IntPtr CreateIconFromResourceEx(IntPtr bits, uint size, bool icon, uint version, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
