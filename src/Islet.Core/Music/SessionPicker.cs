namespace Islet.Core.Music;

/// <summary>
/// MUS-10: which session the island shows. It follows the session that most recently started
/// playing, unless the owner picked one; a manual pick holds until that player closes.
/// </summary>
public sealed class SessionPicker
{
    private readonly Dictionary<string, PlaybackStatus> _lastStatus = [];
    private string? _manual;
    private string? _auto;

    public string? CurrentId { get; private set; }

    public bool IsManual => _manual is not null;

    /// <summary>Feeds a new snapshot; returns true when <see cref="CurrentId"/> changed.</summary>
    public bool Update(MediaSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var ids = snapshot.Sessions.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);

        // A session that just switched to Playing becomes the auto pick.
        foreach (var session in snapshot.Sessions)
        {
            var was = _lastStatus.GetValueOrDefault(session.Id, PlaybackStatus.Closed);
            if (session.IsPlaying && was != PlaybackStatus.Playing)
            {
                _auto = session.Id;
            }

            _lastStatus[session.Id] = session.Status;
        }

        foreach (var gone in _lastStatus.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            _lastStatus.Remove(gone);
        }

        if (_manual is not null && !ids.Contains(_manual))
        {
            _manual = null;
        }

        if (_auto is not null && !ids.Contains(_auto))
        {
            _auto = snapshot.Sessions.FirstOrDefault(s => s.IsPlaying)?.Id;
        }

        var next = _manual
            ?? _auto
            ?? (snapshot.SystemCurrentId is { } system && ids.Contains(system) ? system : null)
            ?? (snapshot.Sessions.Count > 0 ? snapshot.Sessions[0].Id : null);
        var changed = next != CurrentId;
        CurrentId = next;
        return changed;
    }

    /// <summary>The owner chose a session in the picker.</summary>
    public void Pick(string sessionId) => _manual = CurrentId = sessionId;

    public MediaSessionInfo? Current(MediaSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot.Sessions.FirstOrDefault(s => s.Id == CurrentId);
    }
}
