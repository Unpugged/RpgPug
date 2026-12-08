using System.Globalization;
using System.Text;
using System.Text.Json;

namespace RpgCiaBuilder.Core.Build;

/// <summary>
/// Converts a VX Ace game's Movies/*.ogv into what the VxAce3DS runtime plays, because the 3DS
/// has no Theora decoder: &lt;name&gt;.vxm (JPEG frames, at most 400×240 and 30 fps) and
/// &lt;name&gt;.ogg (Vorbis sound, when the movie has any). Needs ffmpeg and ffprobe.
///
/// VXM layout (little-endian), read by VxAce3DS's source/rgss/movie.c:
///   "VXM1", u32 width, u32 height, u32 fps_num, u32 fps_den, u32 frame_count,
///   frame_count × (u32 offset from file start, u32 size), then the baseline JPEG frames.
/// Same format as VxAce3DS's tools/ogv2vxm.py.
/// </summary>
public static class MovieConverter
{
    public const int MaxWidth = 400, MaxHeight = 240, MaxFps = 30;

    /// <summary>JPEG qscale passed to ffmpeg: 2 (best) to 31.</summary>
    public const int JpegQuality = 5;

    public static readonly string[] MovieExtensions = [".ogv", ".ogg", ".webm", ".mp4", ".avi", ".mpg", ".mpeg", ".wmv"];

    /// <summary>
    /// Converts every movie in romfsRoot/Movies (any case) and deletes the originals.
    /// Returns how many movies were converted.
    /// </summary>
    public static async Task<int> ConvertAllAsync(string romfsRoot, string ffmpeg, string ffprobe,
        Action<BuildLogLevel, string> log, CancellationToken ct)
    {
        var moviesDir = Directory.Exists(romfsRoot)
            ? Directory.EnumerateDirectories(romfsRoot)
                .FirstOrDefault(d => string.Equals(Path.GetFileName(d), "Movies", StringComparison.OrdinalIgnoreCase))
            : null;
        if (moviesDir is null) return 0;

        var movies = Directory.EnumerateFiles(moviesDir)
            .Where(f => MovieExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            // A movie's .ogg sound is written next to it, so skip .ogg files that share a name with another movie.
            .ToList();
        var videoBases = movies
            .Where(f => !Path.GetExtension(f).Equals(".ogg", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.ChangeExtension(f, null))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        movies = movies
            .Where(f => !Path.GetExtension(f).Equals(".ogg", StringComparison.OrdinalIgnoreCase)
                        || !videoBases.Contains(Path.ChangeExtension(f, null)))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        int converted = 0;
        foreach (var movie in movies)
        {
            ct.ThrowIfCancellationRequested();
            string name = Path.GetFileName(movie);
            string outBase = Path.ChangeExtension(movie, null);
            try
            {
                var info = await ConvertAsync(movie, outBase, ffmpeg, ffprobe, ct);
                if (info is null)
                {
                    // An .ogg that is only sound is a normal audio file; leave it alone.
                    continue;
                }
                File.Delete(movie);
                converted++;
                log(BuildLogLevel.Info,
                    $"Movie {name}: {info.Width}×{info.Height} at {info.Fps:0.##} fps, {info.FrameCount} frames, " +
                    $"{CiaBuilder.FormatSize(info.Bytes)}{(info.HasAudio ? " + sound" : ", no sound")}.");
            }
            catch (Exception ex) when (ex is BuildException or IOException or JsonException or FormatException)
            {
                // A movie that won't convert shouldn't sink the whole CIA: the runtime skips missing movies.
                TryDelete(outBase + ".vxm");
                File.Delete(movie);
                log(BuildLogLevel.Warning, $"Movie {name} couldn't be converted and will be skipped in game: {ex.Message}");
            }
        }
        return converted;
    }

    public sealed record MovieInfo(int Width, int Height, double Fps, int FrameCount, long Bytes, bool HasAudio);

    /// <summary>
    /// Writes outBase.vxm (and outBase.ogg if the input has sound). Returns null if the input has no video.
    /// </summary>
    public static async Task<MovieInfo?> ConvertAsync(string input, string outBase, string ffmpeg, string ffprobe,
        CancellationToken ct)
    {
        var (video, hasAudio) = await ProbeAsync(ffprobe, input, ct);
        if (video is null) return null;
        var (srcW, srcH, fpsNum, fpsDen) = video.Value;

        if (fpsNum <= 0 || fpsDen <= 0 || (double)fpsNum / fpsDen > MaxFps)
            (fpsNum, fpsDen) = (MaxFps, 1);

        double scale = Math.Min(1.0, Math.Min((double)MaxWidth / srcW, (double)MaxHeight / srcH));
        // Even sizes keep the JPEG encoder's chroma subsampling simple.
        int w = Math.Max(2, (int)(srcW * scale) / 2 * 2);
        int h = Math.Max(2, (int)(srcH * scale) / 2 * 2);

        string tmp = Path.Combine(Path.GetTempPath(), "RpgCiaBuilder", "movie-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(tmp);
        try
        {
            var output = new StringBuilder();
            int code = await ProcessRunner.RunAsync(ffmpeg,
                ["-v", "error", "-y", "-i", Path.GetFullPath(input), "-an",
                 "-vf", $"fps={fpsNum}/{fpsDen},scale={w}:{h}:flags=bicubic,format=yuvj420p",
                 "-q:v", JpegQuality.ToString(CultureInfo.InvariantCulture), "f%06d.jpg"],
                tmp, line => output.AppendLine(line), ct);
            if (code != 0) throw new BuildException($"ffmpeg failed ({code}): {LastLine(output)}");

            var frames = Directory.GetFiles(tmp, "f*.jpg").OrderBy(f => f, StringComparer.Ordinal).ToList();
            if (frames.Count == 0) throw new BuildException("ffmpeg produced no frames.");

            long bytes = WriteVxm(outBase + ".vxm", w, h, (uint)fpsNum, (uint)fpsDen, frames);

            if (hasAudio)
            {
                output.Clear();
                code = await ProcessRunner.RunAsync(ffmpeg,
                    ["-v", "error", "-y", "-i", Path.GetFullPath(input), "-vn", "-c:a", "libvorbis", "-q:a", "4",
                     Path.GetFullPath(outBase + ".ogg")],
                    tmp, line => output.AppendLine(line), ct);
                if (code != 0) throw new BuildException($"ffmpeg couldn't extract the sound ({code}): {LastLine(output)}");
            }
            return new MovieInfo(w, h, (double)fpsNum / fpsDen, frames.Count, bytes, hasAudio);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static long WriteVxm(string path, int w, int h, uint fpsNum, uint fpsDen, IReadOnlyList<string> frames)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs); // BinaryWriter is always little-endian
        bw.Write("VXM1"u8);
        bw.Write((uint)w);
        bw.Write((uint)h);
        bw.Write(fpsNum);
        bw.Write(fpsDen);
        bw.Write((uint)frames.Count);

        long offset = 24 + 8L * frames.Count;
        foreach (var f in frames)
        {
            long size = new FileInfo(f).Length;
            if (offset > uint.MaxValue) throw new BuildException("Movie is too large for the VXM format (over 4 GiB).");
            bw.Write((uint)offset);
            bw.Write((uint)size);
            offset += size;
        }
        foreach (var f in frames) bw.Write(File.ReadAllBytes(f));
        return offset;
    }

    private static async Task<((int W, int H, int FpsNum, int FpsDen)? Video, bool HasAudio)> ProbeAsync(
        string ffprobe, string input, CancellationToken ct)
    {
        var json = new StringBuilder();
        int code = await ProcessRunner.RunAsync(ffprobe,
            ["-v", "error", "-show_streams", "-of", "json=compact=1", Path.GetFullPath(input)],
            Path.GetDirectoryName(Path.GetFullPath(input))!, line => json.AppendLine(line), ct);
        if (code != 0) throw new BuildException($"ffprobe failed ({code}): {LastLine(json)}");

        using var doc = JsonDocument.Parse(json.ToString());
        if (!doc.RootElement.TryGetProperty("streams", out var streams)) return (null, false);

        (int, int, int, int)? video = null;
        bool hasAudio = false;
        foreach (var s in streams.EnumerateArray())
        {
            string? type = s.TryGetProperty("codec_type", out var t) ? t.GetString() : null;
            if (type == "audio") hasAudio = true;
            if (type != "video" || video is not null) continue;
            // Cover art in audio files shows up as a single-picture video stream.
            if (s.TryGetProperty("disposition", out var d) && d.TryGetProperty("attached_pic", out var ap) && ap.GetInt32() == 1)
                continue;
            int width = s.GetProperty("width").GetInt32(), height = s.GetProperty("height").GetInt32();
            var (num, den) = ParseRate(s, "avg_frame_rate") ?? ParseRate(s, "r_frame_rate") ?? (30, 1);
            video = (width, height, num, den);
        }
        return (video, hasAudio);
    }

    private static (int, int)? ParseRate(JsonElement stream, string property)
    {
        if (!stream.TryGetProperty(property, out var p) || p.GetString() is not { } rate) return null;
        var parts = rate.Split('/');
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int num) ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int den) ||
            num <= 0 || den <= 0)
            return null;
        return (num, den);
    }

    private static string LastLine(StringBuilder sb) =>
        sb.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "no output";

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
