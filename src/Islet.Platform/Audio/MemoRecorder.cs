using System.Runtime.InteropServices;
using global::Windows.Media.Capture;
using global::Windows.Media.MediaProperties;
using global::Windows.Storage;

namespace Islet.Platform.Audio;

/// <summary>
/// TLS-18: records the default microphone to an M4A (AAC) file with Windows' own MediaCapture.
/// The microphone is open only between <see cref="StartAsync"/> and <see cref="StopAsync"/>, and
/// Windows shows its own microphone indicator meanwhile. Nothing is kept in memory or logged.
/// </summary>
public sealed class MemoRecorder : IDisposable
{
    private MediaCapture? _capture;
    private string? _file;

    public bool Recording => _capture is not null;

    /// <summary>
    /// Starts recording to a new file in <paramref name="folder"/> named <paramref name="name"/>
    /// (a number is added if it's taken). The result has no file, and says why, when there's no microphone or Windows'
    /// privacy settings block desktop apps from it.
    /// </summary>
    public async Task<MemoStart> StartAsync(string folder, string name)
    {
        if (_capture is not null)
        {
            return new MemoStart(_file, null);
        }

        var capture = new MediaCapture();
        try
        {
            await capture.InitializeAsync(new MediaCaptureInitializationSettings
            {
                StreamingCaptureMode = StreamingCaptureMode.Audio,
                MediaCategory = MediaCategory.Speech,
            });
            Directory.CreateDirectory(folder);
            var storage = await StorageFolder.GetFolderFromPathAsync(folder);
            var file = await storage.CreateFileAsync(name, CreationCollisionOption.GenerateUniqueName);
            await capture.StartRecordToStorageFileAsync(MediaEncodingProfile.CreateM4a(AudioEncodingQuality.Medium), file);
            _capture = capture;
            _file = file.Path;
            return new MemoStart(_file, null);
        }
        catch (UnauthorizedAccessException)
        {
            capture.Dispose();
            return new MemoStart(null, "Windows blocks the microphone for desktop apps (Settings → Privacy & security → Microphone).");
        }
        catch (COMException ex)
        {
            capture.Dispose();
            return new MemoStart(null, unchecked((uint)ex.HResult) == 0xC00D36D5 ? "No microphone found." : "The microphone couldn't start.");
        }
    }

    /// <summary>Stops and closes the microphone; returns the saved file, or null if nothing was recording.</summary>
    public async Task<string?> StopAsync()
    {
        if (_capture is not { } capture)
        {
            return null;
        }

        try
        {
            await capture.StopRecordAsync();
        }
        catch (COMException)
        {
            // The device went away mid-recording; what was written so far is kept.
        }
        finally
        {
            capture.Dispose();
            _capture = null;
        }

        var file = _file;
        _file = null;
        return file is not null && File.Exists(file) ? file : null;
    }

    /// <summary>
    /// Encodes a WAV to M4A (AAC) with Windows' transcoder: a memo-shaped file made without the
    /// microphone, for checks. Returns false if Windows can't transcode it.
    /// </summary>
    public static async Task<bool> EncodeAsync(string wav, string m4a)
    {
        var source = await StorageFile.GetFileFromPathAsync(wav);
        var folder = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(m4a)!);
        var target = await folder.CreateFileAsync(Path.GetFileName(m4a), CreationCollisionOption.ReplaceExisting);
        var prepared = await new global::Windows.Media.Transcoding.MediaTranscoder().PrepareFileTranscodeAsync(source, target, MediaEncodingProfile.CreateM4a(AudioEncodingQuality.Medium));
        if (!prepared.CanTranscode)
        {
            return false;
        }

        await prepared.TranscodeAsync();
        return true;
    }

    public void Dispose()
    {
        _capture?.Dispose();
        _capture = null;
    }
}

/// <summary>The file being recorded, or why recording didn't start.</summary>
public sealed record MemoStart(string? File, string? Problem);
