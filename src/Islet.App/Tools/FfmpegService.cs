using System.IO;
using System.Net.Http;
using Islet.Core;
using Islet.Platform.Media;
using Microsoft.Extensions.Logging;

namespace Islet.App.Tools;

/// <summary>
/// TLS-21: FFmpeg for audio and video, fetched only when the owner presses Download. The pinned
/// build is checked against its SHA-256 before it's unpacked to Islet's tools folder; a mismatch
/// deletes it. Nothing is downloaded otherwise, and file names are never logged.
/// </summary>
public sealed class FfmpegService(IsletPaths paths, ILogger<FfmpegService> logger) : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };

    private string Tools => Path.Combine(paths.Root, "tools");

    public string Exe => Ffmpeg.ExePath(Tools);

    public bool Installed => File.Exists(Exe);

    public bool Downloading { get; private set; }

    /// <summary>Downloads, verifies and unpacks FFmpeg; reports 0–1. False on any failure (nothing is left behind).</summary>
    public async Task<bool> InstallAsync(IProgress<double>? progress, CancellationToken cancel)
    {
        if (Installed)
        {
            return true;
        }

        Downloading = true;
        var zip = Path.Combine(Tools, $"ffmpeg-{Ffmpeg.Version}.zip.part");
        try
        {
            Directory.CreateDirectory(Tools);
            if (_http.DefaultRequestHeaders.UserAgent.Count == 0)
            {
                _http.DefaultRequestHeaders.UserAgent.ParseAdd("Islet/0.1 (Windows desktop companion; ffmpeg on request)");
            }

            logger.LogInformation("FFmpeg {Version}: download started at the owner's request", Ffmpeg.Version);
            using var response = await _http.GetAsync(Ffmpeg.Download, HttpCompletionOption.ResponseHeadersRead, cancel);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancel);
            var verified = await Ffmpeg.SaveVerifiedAsync(stream, zip, Ffmpeg.Sha256, new Progress<long>(n => progress?.Report(Math.Min(1, (double)n / Ffmpeg.DownloadBytes))), cancel);
            if (!verified)
            {
                logger.LogWarning("FFmpeg download didn't match its published SHA-256; deleted, nothing unpacked");
                return false;
            }

            var unpacked = Ffmpeg.Unpack(zip, Exe);
            logger.LogInformation("FFmpeg {Version}: verified and {Result}", Ffmpeg.Version, unpacked ? "unpacked" : "missing ffmpeg.exe");
            return unpacked;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException or InvalidDataException)
        {
            logger.LogInformation("FFmpeg download stopped ({Error})", ex.GetType().Name);
            return false;
        }
        finally
        {
            if (File.Exists(zip))
            {
                File.Delete(zip);
            }

            Downloading = false;
        }
    }

    public Task<string?> ConvertAsync(string input, MediaTarget target, IProgress<double>? progress, CancellationToken cancel) =>
        Ffmpeg.ConvertAsync(Exe, input, target, progress, cancel);

    public void Dispose() => _http.Dispose();
}
