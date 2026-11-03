using System.Net;
using System.Text;
using Islet.Core.Music;
using Islet.Core.Music.Lyrics;
using Islet.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Islet.Core.Tests.Music;

public class LrcParserTests
{
    [Fact]
    public void Parses_stamps_and_sorts()
    {
        var lines = LrcParser.Parse("[00:12.50]second\n[00:03.00]first\n[01:02.345]third\nno stamp here");

        lines.Select(l => l.Text).ShouldBe(["first", "second", "third"]);
        lines[1].Time.ShouldBe(TimeSpan.FromSeconds(12.5));
        lines[2].Time.TotalSeconds.ShouldBe(62.345, tolerance: 0.001);
    }

    [Fact]
    public void A_line_with_several_stamps_repeats()
    {
        var lines = LrcParser.Parse("[00:10.00][00:40.00]chorus");

        lines.Count.ShouldBe(2);
        lines.ShouldAllBe(l => l.Text == "chorus");
    }

    [Fact]
    public void Offset_tag_moves_lines_earlier()
    {
        var lines = LrcParser.Parse("[offset:+500]\n[00:10.00]line");

        lines[0].Time.ShouldBe(TimeSpan.FromSeconds(9.5));
    }

    [Fact]
    public void Empty_or_plain_text_gives_no_synced_lines()
    {
        LrcParser.Parse(null).ShouldBeEmpty();
        LrcParser.Parse("just words").ShouldBeEmpty();
    }

    [Fact]
    public void Current_line_follows_the_position()
    {
        var lyrics = new TrackLyrics(LrcParser.Parse("[00:05.00]a\n[00:10.00]b\n[00:20.00]c"), null, false);

        lyrics.LineAt(TimeSpan.FromSeconds(2)).ShouldBeNull();
        lyrics.LineAt(TimeSpan.FromSeconds(5)).ShouldNotBeNull().Text.ShouldBe("a");
        lyrics.LineAt(TimeSpan.FromSeconds(19.9)).ShouldNotBeNull().Text.ShouldBe("b");
        lyrics.LineAt(TimeSpan.FromMinutes(5)).ShouldNotBeNull().Text.ShouldBe("c");
    }
}

public sealed class LyricsServiceTests : IDisposable
{
    private static readonly MediaTrack Song = new("Blue Monday", "New Order", "Power, Corruption & Lies");

    private readonly TempDirectory _temp = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ILyricsClient _client = Substitute.For<ILyricsClient>();
    private readonly LyricsService _service;

    public LyricsServiceTests()
    {
        var db = new IsletDatabase(_temp.Paths, NullLogger<IsletDatabase>.Instance, pooling: false);
        db.Initialize();
        _service = new LyricsService(db, _client, _time, NullLogger<LyricsService>.Instance);
    }

    public void Dispose() => _temp.Dispose();

    private static TrackLyrics Synced() => new(LrcParser.Parse("[00:01.00]How does it feel"), "How does it feel", false);

    [Fact]
    public async Task Switched_off_never_goes_online()
    {
        var result = await _service.GetAsync(Song, TimeSpan.FromMinutes(7), online: false, TestContext.Current.CancellationToken);

        result.ShouldBe(TrackLyrics.None);
        await _client.DidNotReceiveWithAnyArgs().FindAsync(default!, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Found_lyrics_are_cached_and_work_offline()
    {
        _client.FindAsync(Song, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(Synced());

        (await _service.GetAsync(Song, TimeSpan.FromMinutes(7), online: true, TestContext.Current.CancellationToken)).IsSynced.ShouldBeTrue();
        var offline = await _service.GetAsync(Song, TimeSpan.FromMinutes(7), online: false, TestContext.Current.CancellationToken);

        offline.Lines.ShouldHaveSingleItem().Text.ShouldBe("How does it feel");
        await _client.ReceivedWithAnyArgs(1).FindAsync(default!, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Not_found_is_remembered_for_a_week()
    {
        _client.FindAsync(Song, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns((TrackLyrics?)null);

        await _service.GetAsync(Song, TimeSpan.Zero, online: true, TestContext.Current.CancellationToken);
        await _service.GetAsync(Song, TimeSpan.Zero, online: true, TestContext.Current.CancellationToken);
        await _client.ReceivedWithAnyArgs(1).FindAsync(default!, default, TestContext.Current.CancellationToken);

        _time.Advance(TimeSpan.FromDays(8));
        await _service.GetAsync(Song, TimeSpan.Zero, online: true, TestContext.Current.CancellationToken);
        await _client.ReceivedWithAnyArgs(2).FindAsync(default!, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Offline_errors_give_no_lyrics_instead_of_throwing()
    {
        _client.FindAsync(Song, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns<TrackLyrics?>(_ => throw new HttpRequestException("no network"));

        var result = await _service.GetAsync(Song, TimeSpan.Zero, online: true, TestContext.Current.CancellationToken);

        result.ShouldBe(TrackLyrics.None);
    }
}

public class LrclibClientTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Exact_lookup_sends_the_signature_and_parses_synced_lyrics()
    {
        var handler = new Handler(_ => Json("""{"trackName":"Song","artistName":"Band","duration":200,"instrumental":false,"plainLyrics":"hi","syncedLyrics":"[00:01.00]hi"}"""));
        using var http = new HttpClient(handler);
        var client = new LrclibClient(http, NullLogger<LrclibClient>.Instance);

        var lyrics = await client.FindAsync(new MediaTrack("Song", "Band", "Album"), TimeSpan.FromSeconds(200), TestContext.Current.CancellationToken);

        lyrics.ShouldNotBeNull().IsSynced.ShouldBeTrue();
        var url = handler.Requests.ShouldHaveSingleItem().RequestUri!.ToString();
        url.ShouldContain("api/get?track_name=Song&artist_name=Band&album_name=Album&duration=200");
    }

    [Fact]
    public async Task Falls_back_to_search_and_picks_the_closest_duration()
    {
        var handler = new Handler(r => r.RequestUri!.AbsolutePath.EndsWith("get", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : Json("""[{"duration":320,"instrumental":false,"syncedLyrics":"[00:01.00]long"},{"duration":201,"instrumental":false,"syncedLyrics":"[00:01.00]right"}]"""));
        using var http = new HttpClient(handler);
        var client = new LrclibClient(http, NullLogger<LrclibClient>.Instance);

        var lyrics = await client.FindAsync(new MediaTrack("Song", "Band", ""), TimeSpan.FromSeconds(200), TestContext.Current.CancellationToken);

        lyrics.ShouldNotBeNull().Lines.ShouldHaveSingleItem().Text.ShouldBe("right");
    }

    [Fact]
    public async Task No_close_match_means_no_lyrics()
    {
        var handler = new Handler(r => r.RequestUri!.AbsolutePath.EndsWith("get", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : Json("""[{"duration":400,"instrumental":false,"syncedLyrics":"[00:01.00]other"}]"""));
        using var http = new HttpClient(handler);
        var client = new LrclibClient(http, NullLogger<LrclibClient>.Instance);

        (await client.FindAsync(new MediaTrack("Song", "Band", ""), TimeSpan.FromSeconds(200), TestContext.Current.CancellationToken)).ShouldBeNull();
    }
}
