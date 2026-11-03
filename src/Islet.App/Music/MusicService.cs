using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.Core.Color;
using Islet.Core.Music;
using Islet.Core.Music.Lyrics;
using Islet.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Islet.App.Music;

/// <summary>Artwork ready for the UI: a frozen image plus its accent colour (ISL-14).</summary>
public sealed record Artwork(ImageSource Image, Color? Accent);

/// <summary>
/// The music the island shows: the picked session, its artwork and commands. Wraps the media
/// source; runs only between <see cref="StartAsync"/> and <see cref="StopAsync"/>.
/// <see cref="Changed"/> is raised on the UI thread.
/// </summary>
public sealed class MusicService(IMediaSource source, LyricsService lyrics, ISettingsService settings, ILogger<MusicService> logger) : IDisposable
{
    private const int ArtworkCacheSize = 24;

    private readonly SessionPicker _picker = new();
    private readonly Dictionary<string, Artwork> _artworkByHash = [];
    private readonly LinkedList<string> _artworkOrder = new();
    private CancellationTokenSource? _artworkLoad;
    private (string Id, long Version)? _artworkFor;
    private bool _running;
    private string? _lyricsFor;
    private CancellationTokenSource? _lyricsLoad;

    public event EventHandler? Changed;

    public MediaSnapshot Snapshot { get; private set; } = MediaSnapshot.Empty;

    public MediaSessionInfo? Current => _picker.Current(Snapshot);

    public Artwork? CurrentArtwork { get; private set; }

    public bool IsManualPick => _picker.IsManual;

    /// <summary>MUS-08: lyrics for the current track (empty when off, offline and uncached, or not found).</summary>
    public TrackLyrics CurrentLyrics { get; private set; } = TrackLyrics.None;

    public bool LyricsEnabled => settings.Current.Music.LyricsEnabled;

    public void SetLyricsEnabled(bool on) =>
        settings.Update(s => s with { Music = s.Music with { LyricsEnabled = on } });

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_running)
        {
            return;
        }

        _running = true;
        source.Changed += OnSourceChanged;
        settings.Changed += OnSettingsChanged;
        try
        {
            await source.StartAsync(cancellationToken);
            OnSourceChanged(source, source.Snapshot);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Media sessions unavailable");
        }
    }

    public async Task StopAsync()
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        source.Changed -= OnSourceChanged;
        settings.Changed -= OnSettingsChanged;
        await source.StopAsync();
        Snapshot = MediaSnapshot.Empty;
        CurrentArtwork = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Pick(string sessionId)
    {
        _picker.Pick(sessionId);
        Refresh();
    }

    public Task TogglePlayPauseAsync() => Current is { } s ? source.TogglePlayPauseAsync(s.Id) : Task.CompletedTask;

    public Task NextAsync() => Current is { } s ? source.NextAsync(s.Id) : Task.CompletedTask;

    public Task PreviousAsync() => Current is { } s ? source.PreviousAsync(s.Id) : Task.CompletedTask;

    public Task SeekAsync(TimeSpan position) => Current is { } s ? source.SeekAsync(s.Id, position) : Task.CompletedTask;

    public void Dispose()
    {
        _artworkLoad?.Cancel();
        _artworkLoad?.Dispose();
        _ = StopAsync();
    }

    private void OnSourceChanged(object? sender, MediaSnapshot snapshot) =>
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (!_running)
            {
                return;
            }

            Snapshot = snapshot;
            _picker.Update(snapshot);
            Refresh();
        });

    private void Refresh()
    {
        var current = Current;
        logger.LogDebug("Music: {Count} sessions; current {App} {Status} \"{Title}\" by {Artist}", Snapshot.Sessions.Count, current?.AppName, current?.Status, current?.Track.Title, current?.Track.Artist);
        if (current is null)
        {
            CurrentArtwork = null;
            _artworkFor = null;
        }
        else if (_artworkFor != (current.Id, current.ThumbnailVersion))
        {
            _artworkFor = (current.Id, current.ThumbnailVersion);
            _ = LoadArtworkAsync(current.Id);
        }

        if (current?.Track.Key != _lyricsFor)
        {
            _lyricsFor = current?.Track.Key;
            CurrentLyrics = TrackLyrics.None;
            if (current is { Track.IsEmpty: false })
            {
                _ = LoadLyricsAsync(current);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnSettingsChanged(object? sender, Islet.Core.Settings.SettingsChangedEventArgs e)
    {
        if (e.Previous.Music.LyricsEnabled != e.Current.Music.LyricsEnabled)
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                _lyricsFor = null;
                Refresh();
            });
        }
    }

    private async Task LoadLyricsAsync(MediaSessionInfo session)
    {
        _lyricsLoad?.Cancel();
        _lyricsLoad?.Dispose();
        var cts = _lyricsLoad = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var duration = session.Timeline?.Duration ?? TimeSpan.Zero;
        var result = await Task.Run(() => lyrics.GetAsync(session.Track, duration, LyricsEnabled, cts.Token), cts.Token).ConfigureAwait(true);
        if (!cts.IsCancellationRequested && Current?.Track.Key == session.Track.Key)
        {
            CurrentLyrics = result;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>MUS-01: decode off the UI thread; cache by content hash.</summary>
    private async Task LoadArtworkAsync(string sessionId)
    {
        _artworkLoad?.Cancel();
        _artworkLoad?.Dispose();
        var cts = _artworkLoad = new CancellationTokenSource();
        try
        {
            var bytes = await source.GetThumbnailAsync(sessionId, cts.Token);
            Artwork? artwork = null;
            if (bytes is { Length: > 0 })
            {
                var hash = Convert.ToHexString(SHA256.HashData(bytes));
                if (!_artworkByHash.TryGetValue(hash, out artwork))
                {
                    artwork = await Task.Run(() => Decode(bytes), cts.Token);
                    if (artwork is not null)
                    {
                        Remember(hash, artwork);
                    }
                }
            }

            if (!cts.IsCancellationRequested && Current?.Id == sessionId)
            {
                CurrentArtwork = artwork;
                logger.LogDebug("Artwork for {Session}: {Accent}", sessionId, artwork?.Accent?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none");
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (OperationCanceledException)
        {
            // A newer track replaced this one.
        }
    }

    private void Remember(string hash, Artwork artwork)
    {
        _artworkByHash[hash] = artwork;
        _artworkOrder.AddFirst(hash);
        while (_artworkOrder.Count > ArtworkCacheSize)
        {
            _artworkByHash.Remove(_artworkOrder.Last!.Value);
            _artworkOrder.RemoveLast();
        }
    }

    private static Artwork? Decode(byte[] bytes)
    {
        try
        {
            var image = Load(bytes, 160);
            var small = new FormatConvertedBitmap(Load(bytes, 32), PixelFormats.Bgra32, null, 0);
            var stride = small.PixelWidth * 4;
            var data = new byte[stride * small.PixelHeight];
            small.CopyPixels(data, stride, 0);
            var pixels = new List<Rgb>(data.Length / 4);
            for (var i = 0; i < data.Length; i += 4)
            {
                pixels.Add(new Rgb(data[i + 2], data[i + 1], data[i]));
            }

            var accent = ColorExtractor.Accent(pixels, new Rgb(0, 0, 0));
            return new Artwork(image, accent is { } a ? Color.FromRgb(a.R, a.G, a.B) : null);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException)
        {
            return null;
        }
    }

    private static BitmapImage Load(byte[] bytes, int width)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = new MemoryStream(bytes);
        image.DecodePixelWidth = width;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
