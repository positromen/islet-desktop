using System.IO;
using System.Media;
using Islet.Core.Notifications;
using Microsoft.Extensions.Logging;

namespace Islet.App.Notifications;

/// <summary>
/// ACT-15: plays a notification sound at a volume, off the UI thread.
/// - The sound is either one of the bundled originals (Assets/Sounds, made by scripts/make-sounds.py)
///   or the owner's own .wav (at most 2 MB).
/// - Volume is applied by scaling 16-bit PCM samples, so no audio library is needed; other .wav
///   formats play at their own level.
/// - A new sound replaces one still playing, and the same sound within half a second plays once.
/// </summary>
public sealed class NotificationSounds(ILogger<NotificationSounds> logger) : IDisposable
{
    public const long MaxFileBytes = 2 * 1024 * 1024;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, byte[]> _bundled = [];
    private SoundPlayer? _player;
    private string? _last;
    private DateTimeOffset _lastAt;

    public static string BundledPath(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds", name + ".wav");

    public void Play(string sound, int volume)
    {
        var now = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            if (sound == _last && now - _lastAt < TimeSpan.FromMilliseconds(500))
            {
                return;
            }

            _last = sound;
            _lastAt = now;
        }

        _ = Task.Run(() => PlayNow(sound, volume));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _player?.Dispose();
            _player = null;
        }
    }

    private void PlayNow(string sound, int volume)
    {
        try
        {
            var bytes = Load(sound) ?? Load(NotificationPolicy.DefaultSound);
            if (bytes is null || volume <= 0)
            {
                return;
            }

            var player = new SoundPlayer(new MemoryStream(WavVolume.Scale(bytes, volume / 100.0)));
            lock (_gate)
            {
                _player?.Stop();
                _player?.Dispose();
                _player = player;
            }

            player.Play();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Notification sound {Sound} couldn't play", Path.GetFileName(sound));
        }
    }

    private byte[]? Load(string sound)
    {
        if (NotificationPolicy.BundledSounds.Contains(sound))
        {
            lock (_gate)
            {
                if (_bundled.TryGetValue(sound, out var cached))
                {
                    return cached;
                }
            }

            var path = BundledPath(sound);
            if (!File.Exists(path))
            {
                return null;
            }

            var bytes = File.ReadAllBytes(path);
            lock (_gate)
            {
                _bundled[sound] = bytes;
            }

            return bytes;
        }

        // The owner's own file: only a .wav, only a reasonable size.
        var file = new FileInfo(sound);
        if (!file.Extension.Equals(".wav", StringComparison.OrdinalIgnoreCase) || !file.Exists || file.Length > MaxFileBytes)
        {
            logger.LogInformation("Notification sound {File} isn't a .wav under 2 MB; using the chime", file.Name);
            return null;
        }

        return File.ReadAllBytes(file.FullName);
    }
}
