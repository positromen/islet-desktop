using Islet.App.Music;
using Islet.Core.Island;

namespace Islet.App.Island.Modes;

/// <summary>Modules whose peek summary or glow changes live raise <see cref="Updated"/>.</summary>
public interface IIslandModuleUpdates
{
    event EventHandler? Updated;
}

/// <summary>
/// The Music mode (MUS). Created only while the mode is enabled; it starts watching media
/// sessions when created and stops when disposed (CUS-09: a disabled mode does no work).
/// </summary>
public sealed class MusicModule : IIslandModule, IIslandModuleUpdates, IDisposable
{
    private readonly MusicService _music;
    private readonly Motion.RenderLoop _renderLoop;

    public MusicModule(MusicService music, Motion.RenderLoop renderLoop)
    {
        _music = music;
        _renderLoop = renderLoop;
        _music.Changed += OnMusicChanged;
        _ = _music.StartAsync(CancellationToken.None);
    }

    public event EventHandler? Updated;

    public string Id => "music";

    public string Title => "Music";

    public string Glyph => "";

    public int Order => 1;

    public double ExpandedHeight => 226;

    public string PeekSummary => _music.Current is { Track.IsEmpty: false } s
        ? string.IsNullOrWhiteSpace(s.Track.Artist) ? s.Track.Title : $"{s.Track.Title} — {s.Track.Artist}"
        : "Nothing playing";

    public object CreateExpandedView() => new MusicView(_music, _renderLoop);

    public void Activate()
    {
        // The view starts its own progress timer while it's on screen.
    }

    public void Deactivate()
    {
        // Nothing runs per activation; session watching lives as long as the module.
    }

    public void Dispose()
    {
        _music.Changed -= OnMusicChanged;
        _ = _music.StopAsync();
    }

    private void OnMusicChanged(object? sender, EventArgs e) => Updated?.Invoke(this, EventArgs.Empty);
}
