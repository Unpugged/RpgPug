using System.Text;

namespace RpgCiaBuilder.Core.Build;

public static class WavFile
{
    /// <summary>The Home Menu plays at most ~3 seconds of banner audio.</summary>
    public static readonly TimeSpan MaxBannerDuration = TimeSpan.FromSeconds(3);

    /// <summary>Writes a 16-bit mono PCM WAV of silence (bannertool requires some audio).</summary>
    public static void WriteSilence(string path, double seconds = 1.0, int sampleRate = 22050)
    {
        int samples = (int)(seconds * sampleRate);
        int dataSize = samples * 2;
        using var w = new BinaryWriter(File.Create(path));
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + dataSize);
        w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt "));
        w.Write(16);                 // fmt chunk size
        w.Write((short)1);           // PCM
        w.Write((short)1);           // mono
        w.Write(sampleRate);
        w.Write(sampleRate * 2);     // byte rate
        w.Write((short)2);           // block align
        w.Write((short)16);          // bits per sample
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(dataSize);
        w.Write(new byte[dataSize]);
    }

    /// <summary>Duration of a PCM WAV file, or null if it isn't a readable WAV.</summary>
    public static TimeSpan? GetDuration(string path)
    {
        try
        {
            using var r = new BinaryReader(File.OpenRead(path));
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "RIFF") return null;
            r.ReadInt32();
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "WAVE") return null;

            int byteRate = 0;
            while (r.BaseStream.Position + 8 <= r.BaseStream.Length)
            {
                string id = Encoding.ASCII.GetString(r.ReadBytes(4));
                int size = r.ReadInt32();
                long next = r.BaseStream.Position + size + (size & 1);
                if (id == "fmt " && size >= 16)
                {
                    r.ReadInt16(); r.ReadInt16(); r.ReadInt32();
                    byteRate = r.ReadInt32();
                }
                else if (id == "data")
                {
                    return byteRate > 0 ? TimeSpan.FromSeconds((double)size / byteRate) : null;
                }
                if (size < 0 || next > r.BaseStream.Length) break;
                r.BaseStream.Position = next;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return null;
    }
}
