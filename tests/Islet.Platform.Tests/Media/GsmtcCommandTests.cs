using System.Diagnostics;
using Islet.Core.Music;
using Islet.Platform.Media;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Platform.Tests.Media;

/// <summary>
/// Drives a real media session: the muted test player in spikes/fake-player. Skipped when that
/// harness isn't built (dotnet build spikes/fake-player).
/// </summary>
public sealed class GsmtcCommandTests : IDisposable
{
    private const string Title = "Islet command test";
    private readonly GsmtcMediaSource _source = new(NullLogger<GsmtcMediaSource>.Instance);
    private System.Diagnostics.Process? _player;

    public void Dispose()
    {
        _source.Dispose();
        if (_player is { HasExited: false })
        {
            _player.Kill();
        }

        _player?.Dispose();
    }

    [Fact]
    public async Task Play_pause_and_seek_reach_the_player()
    {
        var ct = TestContext.Current.CancellationToken;
        var exe = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, @"..\..\..\..\..\spikes\fake-player\bin\Debug\net10.0-windows10.0.22621.0\FakePlayer.exe"));
        if (!File.Exists(exe))
        {
            Assert.Skip("Build spikes/fake-player to run this test.");
        }

        _player = System.Diagnostics.Process.Start(new ProcessStartInfo(exe, $"\"{Title}\" \"Test\" 60 0") { CreateNoWindow = true, UseShellExecute = false });
        await _source.StartAsync(ct);
        var session = await WaitFor("playing", s => s.Track.Title == Title && s.IsPlaying, ct);

        (await _source.TogglePlayPauseAsync(session.Id)).ShouldBeTrue();
        await WaitFor("paused", s => s.Id == session.Id && s.Status == PlaybackStatus.Paused, ct);

        (await _source.TogglePlayPauseAsync(session.Id)).ShouldBeTrue();
        await WaitFor("playing again", s => s.Id == session.Id && s.IsPlaying, ct);
        (await _source.SeekAsync(session.Id, TimeSpan.FromSeconds(30))).ShouldBeTrue();
        // The Windows MediaPlayer harness reports its post-seek position with a lag; real players are
        // checked in the exit demo. Here: the seek is accepted and lands near the target.
        var seeked = await WaitFor("seeked", s => s.Id == session.Id && s.Timeline is { } t && Math.Abs(t.Position.TotalSeconds - 30) < 15, ct);
        seeked.Timeline.ShouldNotBeNull();

        (await _source.GetThumbnailAsync(session.Id, ct)).ShouldNotBeNull().Length.ShouldBeGreaterThan(100);
    }

    private async Task<MediaSessionInfo> WaitFor(string step, Func<MediaSessionInfo, bool> condition, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            if (_source.Snapshot.Sessions.FirstOrDefault(condition) is { } match)
            {
                return match;
            }

            await Task.Delay(100, ct);
        }

        var seen = string.Join("; ", _source.Snapshot.Sessions.Select(x => $"{x.AppName} {x.Status} '{x.Track.Title}' {x.Timeline?.Position}"));
        throw new TimeoutException($"Never reached '{step}'. Sessions: {seen}");
    }
}
