using Islet.Platform.Media;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Platform.Tests.Media;

public sealed class GsmtcMediaSourceTests(ITestOutputHelper output) : IDisposable
{
    private readonly GsmtcMediaSource _source = new(NullLogger<GsmtcMediaSource>.Instance);

    public void Dispose() => _source.Dispose();

    [Fact]
    public async Task Starts_and_lists_whatever_is_playing()
    {
        await _source.StartAsync(TestContext.Current.CancellationToken);

        var snapshot = _source.Snapshot;
        foreach (var s in snapshot.Sessions)
        {
            output.WriteLine($"{s.AppName} | {s.Status} | {s.Track.Title} — {s.Track.Artist} | {s.Controls} | {s.Timeline?.Position:mm\\:ss}/{s.Timeline?.End:mm\\:ss}");
        }

        snapshot.Sessions.Select(s => s.Id).Distinct().Count().ShouldBe(snapshot.Sessions.Count);
    }

    [Fact]
    public async Task Commands_for_an_unknown_session_return_false()
    {
        await _source.StartAsync(TestContext.Current.CancellationToken);

        (await _source.TogglePlayPauseAsync("nope")).ShouldBeFalse();
        (await _source.GetThumbnailAsync("nope", TestContext.Current.CancellationToken)).ShouldBeNull();
    }
}
