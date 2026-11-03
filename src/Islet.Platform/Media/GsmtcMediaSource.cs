using System.Runtime.InteropServices;
using Islet.Core.Music;
using Microsoft.Extensions.Logging;
using Windows.Media.Control;
using Windows.Storage.Streams;
using WinAppInfo = Windows.ApplicationModel.AppInfo;

namespace Islet.Platform.Media;

/// <summary>
/// MUS-01…05, 10…14: Windows' Global System Media Transport Controls. One entry per session object
/// (a browser can expose several tabs under the same app id). Events arrive on WinRT threads; every
/// refresh runs on the pool and <see cref="Changed"/> fires there.
/// </summary>
public sealed class GsmtcMediaSource(ILogger<GsmtcMediaSource> logger) : IMediaSource, IDisposable
{
    private static readonly Dictionary<string, string> KnownApps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Spotify.exe"] = "Spotify",
        ["chrome"] = "Chrome",
        ["msedge"] = "Edge",
        ["308046B0AF4A39CB"] = "Firefox",
        ["vlc.exe"] = "VLC",
        ["brave"] = "Brave",
        ["opera"] = "Opera",
    };

    private readonly ILogger _log = logger;
    private readonly Lock _gate = new();
    private readonly List<Tracked> _sessions = [];
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private int _nextId;

    public event EventHandler<MediaSnapshot>? Changed;

    public MediaSnapshot Snapshot { get; private set; } = MediaSnapshot.Empty;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_manager is not null)
        {
            return;
        }

        _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(cancellationToken);
        _manager.SessionsChanged += OnSessionsChanged;
        _manager.CurrentSessionChanged += OnSessionsChanged;
        await SyncAsync();
        logger.LogInformation("Media sessions watched");
    }

    public Task StopAsync()
    {
        if (_manager is not null)
        {
            _manager.SessionsChanged -= OnSessionsChanged;
            _manager.CurrentSessionChanged -= OnSessionsChanged;
            _manager = null;
        }

        lock (_gate)
        {
            foreach (var t in _sessions)
            {
                t.Detach();
            }

            _sessions.Clear();
        }

        Snapshot = MediaSnapshot.Empty;
        return Task.CompletedTask;
    }

    public void Dispose() => _ = StopAsync();

    public Task<bool> TogglePlayPauseAsync(string sessionId) => Run(sessionId, s => s.TryTogglePlayPauseAsync().AsTask());

    public Task<bool> NextAsync(string sessionId) => Run(sessionId, s => s.TrySkipNextAsync().AsTask());

    public Task<bool> PreviousAsync(string sessionId) => Run(sessionId, s => s.TrySkipPreviousAsync().AsTask());

    public async Task<bool> SeekAsync(string sessionId, TimeSpan position)
    {
        var ok = await Run(sessionId, s => s.TryChangePlaybackPositionAsync(position.Ticks).AsTask());
        if (ok)
        {
            // Some players only republish their timeline later; read it back once the seek lands.
            await Task.Delay(300);
            Tracked? tracked;
            lock (_gate)
            {
                tracked = _sessions.FirstOrDefault(t => t.Id == sessionId);
            }

            tracked?.RefreshTimelineNow();
            Publish();
        }

        return ok;
    }

    public async Task<byte[]?> GetThumbnailAsync(string sessionId, CancellationToken cancellationToken)
    {
        var session = Find(sessionId);
        if (session is null)
        {
            return null;
        }

        try
        {
            var properties = await session.TryGetMediaPropertiesAsync().AsTask(cancellationToken);
            if (properties?.Thumbnail is not { } reference)
            {
                return null;
            }

            using var stream = await reference.OpenReadAsync().AsTask(cancellationToken);
            if (stream.Size is 0 or > 16 * 1024 * 1024)
            {
                return null;
            }

            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size).AsTask(cancellationToken);
            var bytes = new byte[stream.Size];
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "No thumbnail for {Session}", sessionId);
            return null;
        }
    }

    private async Task<bool> Run(string sessionId, Func<GlobalSystemMediaTransportControlsSession, Task<bool>> action)
    {
        var session = Find(sessionId);
        if (session is null)
        {
            return false;
        }

        try
        {
            return await action(session);
        }
        catch (COMException ex)
        {
            logger.LogWarning(ex, "Media command failed for {Session}", sessionId);
            return false;
        }
    }

    private GlobalSystemMediaTransportControlsSession? Find(string id)
    {
        lock (_gate)
        {
            return _sessions.FirstOrDefault(t => t.Id == id)?.Session;
        }
    }

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, object args) => _ = SyncAsync();

    private async Task SyncAsync()
    {
        if (_manager is not { } manager)
        {
            return;
        }

        IReadOnlyList<GlobalSystemMediaTransportControlsSession> current;
        try
        {
            current = manager.GetSessions();
        }
        catch (COMException ex)
        {
            logger.LogWarning(ex, "Couldn't list media sessions");
            return;
        }

        List<Tracked> added = [];
        lock (_gate)
        {
            foreach (var gone in _sessions.Where(t => !current.Any(s => ReferenceEquals(s, t.Session))).ToList())
            {
                gone.Detach();
                _sessions.Remove(gone);
            }

            foreach (var session in current.Where(s => !_sessions.Any(t => ReferenceEquals(t.Session, s))))
            {
                var tracked = new Tracked($"{session.SourceAppUserModelId}#{++_nextId}", session, AppName(session.SourceAppUserModelId), this);
                _sessions.Add(tracked);
                added.Add(tracked);
            }
        }

        foreach (var tracked in added)
        {
            await tracked.RefreshAllAsync();
        }

        Publish();
    }

    private void Publish()
    {
        MediaSnapshot snapshot;
        lock (_gate)
        {
            string? system = null;
            try
            {
                var currentSession = _manager?.GetCurrentSession();
                system = _sessions.FirstOrDefault(t => ReferenceEquals(t.Session, currentSession))?.Id;
            }
            catch (COMException)
            {
                // Keep null.
            }

            snapshot = new MediaSnapshot([.. _sessions.Select(t => t.Info)], system);
        }

        Snapshot = snapshot;
        Changed?.Invoke(this, snapshot);
    }

    private static string AppName(string aumid)
    {
        if (KnownApps.TryGetValue(aumid, out var known))
        {
            return known;
        }

        try
        {
            var name = WinAppInfo.GetFromAppUserModelId(aumid)?.DisplayInfo?.DisplayName;
            if (!string.IsNullOrWhiteSpace(name))
            {
                return name;
            }
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            // Unpackaged apps often have no AppInfo.
        }

        var bang = aumid.LastIndexOf('!');
        var plain = bang >= 0 ? aumid[(bang + 1)..] : aumid;
        return plain.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? plain[..^4] : plain;
    }

    private sealed class Tracked
    {
        private readonly GsmtcMediaSource _owner;

        public Tracked(string id, GlobalSystemMediaTransportControlsSession session, string appName, GsmtcMediaSource owner)
        {
            Id = id;
            Session = session;
            _owner = owner;
            Info = new MediaSessionInfo(id, appName, MediaTrack.Empty, PlaybackStatus.Opened, MediaControls.None, null, 0);
            session.MediaPropertiesChanged += OnProperties;
            session.PlaybackInfoChanged += OnPlayback;
            session.TimelinePropertiesChanged += OnTimeline;
        }

        public string Id { get; }

        public GlobalSystemMediaTransportControlsSession Session { get; }

        public MediaSessionInfo Info { get; private set; }

        public void Detach()
        {
            Session.MediaPropertiesChanged -= OnProperties;
            Session.PlaybackInfoChanged -= OnPlayback;
            Session.TimelinePropertiesChanged -= OnTimeline;
        }

        public async Task RefreshAllAsync()
        {
            await RefreshPropertiesAsync();
            RefreshPlayback();
            RefreshTimeline();
        }

        private void OnProperties(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) =>
            _ = Task.Run(async () =>
            {
                await RefreshPropertiesAsync();
                RefreshTimeline();
                _owner.Publish();
            });

        private void OnPlayback(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
        {
            RefreshPlayback();
            RefreshTimeline();
            _owner.Publish();
        }

        private void OnTimeline(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args)
        {
            RefreshTimeline();
            _owner.Publish();
        }

        private async Task RefreshPropertiesAsync()
        {
            try
            {
                var p = await Session.TryGetMediaPropertiesAsync().AsTask();
                if (p is null)
                {
                    return;
                }

                var track = new MediaTrack(p.Title ?? string.Empty, p.Artist ?? string.Empty, p.AlbumTitle ?? string.Empty);
                Info = Info with
                {
                    Track = track,
                    ThumbnailVersion = track.Key != Info.Track.Key || p.Thumbnail is not null ? Info.ThumbnailVersion + 1 : Info.ThumbnailVersion,
                };
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                _owner._log.LogDebug(ex, "Media properties unavailable for {Session}", Id);
            }
        }

        private void RefreshPlayback()
        {
            try
            {
                var info = Session.GetPlaybackInfo();
                var c = info.Controls;
                var controls = MediaControls.None;
                if (c.IsPlayPauseToggleEnabled || c.IsPlayEnabled || c.IsPauseEnabled)
                {
                    controls |= MediaControls.PlayPause;
                }

                if (c.IsNextEnabled)
                {
                    controls |= MediaControls.Next;
                }

                if (c.IsPreviousEnabled)
                {
                    controls |= MediaControls.Previous;
                }

                if (c.IsPlaybackPositionEnabled)
                {
                    controls |= MediaControls.Seek;
                }

                Info = Info with
                {
                    Controls = controls,
                    Status = info.PlaybackStatus switch
                    {
                        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => PlaybackStatus.Playing,
                        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => PlaybackStatus.Paused,
                        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped => PlaybackStatus.Stopped,
                        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing => PlaybackStatus.Changing,
                        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed => PlaybackStatus.Closed,
                        _ => PlaybackStatus.Opened,
                    },
                    Timeline = Info.Timeline is { } t ? t with { Rate = info.PlaybackRate ?? 1 } : null,
                };
            }
            catch (COMException ex)
            {
                _owner._log.LogDebug(ex, "Playback info unavailable for {Session}", Id);
            }
        }

        public void RefreshTimelineNow() => RefreshTimeline();

        private void RefreshTimeline()
        {
            try
            {
                var t = Session.GetTimelineProperties();
                var rate = Info.Timeline?.Rate ?? 1;
                Info = Info with { Timeline = new MediaTimeline(t.Position, t.StartTime, t.EndTime, t.LastUpdatedTime, rate) };
            }
            catch (COMException ex)
            {
                _owner._log.LogDebug(ex, "Timeline unavailable for {Session}", Id);
            }
        }
    }
}
