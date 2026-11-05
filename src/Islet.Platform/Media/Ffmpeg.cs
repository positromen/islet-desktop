using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Islet.Platform.Media;

/// <summary>An audio or video format FFmpeg writes, with its arguments.</summary>
public sealed record MediaTarget(string Name, string Extension, string Arguments, bool AudioOnly);

/// <summary>
/// TLS-21: audio and video conversion with FFmpeg, which Islet doesn't ship. One pinned build is
/// downloaded only when the owner asks, checked against its published SHA-256 before anything is
/// unpacked, and only ffmpeg.exe is taken from it, to a fixed path. Outputs go next to the
/// original and never replace a file (FFmpeg runs with -n).
/// </summary>
public static partial class Ffmpeg
{
    public const string Version = "9.0.2";

    /// <summary>gyan.dev's essentials build (GPL; run as a separate program, not linked).</summary>
    public static readonly Uri Download = new("https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.0.2-essentials_build.zip");

    public const string Sha256 = "60f467265b1e312373dbcd92200c2618a74850f98d3d078e94296bb3fa2047ba";

    public const long DownloadBytes = 114_768_076;

    public static IReadOnlyList<MediaTarget> Targets { get; } =
    [
        new("MP3", ".mp3", "-vn -c:a libmp3lame -q:a 2", AudioOnly: true),
        new("M4A", ".m4a", "-vn -c:a aac -b:a 192k", AudioOnly: true),
        new("WAV", ".wav", "-vn -c:a pcm_s16le", AudioOnly: true),
        new("MP4", ".mp4", "-c:v libx264 -preset medium -crf 23 -pix_fmt yuv420p -c:a aac -b:a 160k -movflags +faststart", AudioOnly: false),
        new("GIF", ".gif", "-an -vf \"fps=12,scale='min(480,iw)':-2:flags=lanczos,split[a][b];[a]palettegen[p];[b][p]paletteuse\" -loop 0", AudioOnly: false),
    ];

    private static readonly HashSet<string> Audio = new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".m4a", ".aac", ".wav", ".flac", ".ogg", ".opus", ".wma" };

    private static readonly HashSet<string> Video = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mov", ".mkv", ".webm", ".avi", ".wmv", ".m4v", ".gif" };

    public static bool IsAudio(string path) => Audio.Contains(Path.GetExtension(path));

    public static bool IsVideo(string path) => Video.Contains(Path.GetExtension(path));

    /// <summary>The targets that make sense for a file: audio only for audio, everything for video.</summary>
    public static IEnumerable<MediaTarget> TargetsFor(string path) =>
        IsVideo(path) ? Targets : IsAudio(path) ? Targets.Where(t => t.AudioOnly) : [];

    /// <summary>Where the unpacked ffmpeg.exe lives under <paramref name="toolsFolder"/>.</summary>
    public static string ExePath(string toolsFolder) => Path.Combine(toolsFolder, $"ffmpeg-{Version}", "ffmpeg.exe");

    /// <summary>
    /// Copies the download to <paramref name="zipFile"/> while hashing it; a wrong hash deletes the
    /// file and returns false, so nothing unverified is ever unpacked or run.
    /// </summary>
    public static async Task<bool> SaveVerifiedAsync(Stream download, string zipFile, string expectedSha256, IProgress<long>? progress, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(download);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;
        await using (var file = File.Create(zipFile))
        {
            int read;
            while ((read = await download.ReadAsync(buffer, cancel)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), cancel);
                total += read;
                progress?.Report(total);
            }
        }

        if (Convert.ToHexStringLower(hash.GetHashAndReset()) == expectedSha256)
        {
            return true;
        }

        File.Delete(zipFile);
        return false;
    }

    /// <summary>Takes only bin/ffmpeg.exe out of the verified zip, to <paramref name="exePath"/>.</summary>
    public static bool Unpack(string zipFile, string exePath)
    {
        using var zip = ZipFile.OpenRead(zipFile);
        var entry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(exePath)!);
        entry.ExtractToFile(exePath, overwrite: true);
        return true;
    }

    /// <summary>The command line for one conversion (FFmpeg's -n: never overwrite).</summary>
    public static string Arguments(string input, string output, MediaTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return $"-hide_banner -nostdin -n -i \"{input}\" {target.Arguments} \"{output}\"";
    }

    /// <summary>Runs FFmpeg; reports 0–1 from its "time=" lines against the input's duration. Returns the output, or null.</summary>
    public static async Task<string?> ConvertAsync(string exe, string input, MediaTarget target, IProgress<double>? progress, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(target);
        var output = ImageConverter.FreeName(Path.ChangeExtension(input, target.Extension));
        var start = new ProcessStartInfo(exe, Arguments(input, output, target))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
        };
        using var process = global::System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("FFmpeg didn't start.");
        TimeSpan? duration = null;
        string? line;
        while ((line = await process.StandardError.ReadLineAsync(cancel)) is not null)
        {
            duration ??= ParseDuration(line);
            if (duration is { TotalSeconds: > 0 } d && ParseTime(line) is { } at)
            {
                progress?.Report(Math.Clamp(at / d, 0, 1));
            }
        }

        await process.WaitForExitAsync(cancel);
        if (process.ExitCode == 0 && File.Exists(output))
        {
            return output;
        }

        if (File.Exists(output))
        {
            File.Delete(output); // A half-written file isn't a result.
        }

        return null;
    }

    /// <summary>"  Duration: 00:01:02.50, start: …" → 62.5 s.</summary>
    public static TimeSpan? ParseDuration(string line) =>
        DurationLine().Match(line ?? string.Empty) is { Success: true } m ? Clock(m.Groups[1].Value) : null;

    /// <summary>"size= … time=00:00:31.20 bitrate= …" → 31.2 s.</summary>
    public static TimeSpan? ParseTime(string line) =>
        TimeLine().Match(line ?? string.Empty) is { Success: true } m ? Clock(m.Groups[1].Value) : null;

    private static TimeSpan? Clock(string text) =>
        TimeSpan.TryParseExact(text, @"hh\:mm\:ss\.FFFFFFF", CultureInfo.InvariantCulture, out var value) ? value : null;

    [GeneratedRegex(@"Duration:\s*(\d{2}:\d{2}:\d{2}\.\d+)")]
    private static partial Regex DurationLine();

    [GeneratedRegex(@"time=\s*(\d{2}:\d{2}:\d{2}\.\d+)")]
    private static partial Regex TimeLine();
}
