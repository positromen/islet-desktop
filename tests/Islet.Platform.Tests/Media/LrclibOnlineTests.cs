using Islet.Core.Music;
using Islet.Core.Music.Lyrics;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Platform.Tests.Media;

/// <summary>Talks to the real lrclib.net. Runs only with ISLET_ONLINE_TESTS=1 (network is opt-in).</summary>
public class LrclibOnlineTests(ITestOutputHelper output)
{
    [Fact]
    public async Task A_popular_song_has_synced_lyrics()
    {
        if (Environment.GetEnvironmentVariable("ISLET_ONLINE_TESTS") != "1")
        {
            Assert.Skip("Set ISLET_ONLINE_TESTS=1 to call lrclib.net.");
        }

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(LrclibClient.UserAgent);
        var client = new LrclibClient(http, NullLogger<LrclibClient>.Instance);

        var lyrics = await client.FindAsync(new MediaTrack("Blue Monday", "New Order", ""), TimeSpan.FromSeconds(449), TestContext.Current.CancellationToken);

        lyrics.ShouldNotBeNull().IsSynced.ShouldBeTrue();
        output.WriteLine($"{lyrics.Lines.Count} lines; first: {lyrics.Lines[0].Time} {lyrics.Lines[0].Text}");
        lyrics.LineAt(TimeSpan.FromMinutes(2)).ShouldNotBeNull();
    }
}
