using System.Net;
using Islet.Core.Calendar;
using Islet.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.Calendar;

public sealed class FeedFetcherTests
{
    private const string Secret = "https://calendar.example.com/private-abc123/basic.ics";
    private const string Body = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nEND:VCALENDAR\r\n";

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Last = request;
            return Task.FromResult(respond(request));
        }
    }

    private static async Task<(FeedFetch Result, Handler Handler)> Fetch(Func<HttpRequestMessage, HttpResponseMessage> respond, string? etag = null)
    {
        var handler = new Handler(respond);
        using var http = new HttpClient(handler);
        var result = await new FeedFetcher(http).FetchAsync(new Uri(Secret), etag, null, TestContext.Current.CancellationToken);
        return (result, handler);
    }

    [Fact]
    public async Task A_calendar_comes_back_with_its_etag()
    {
        var (result, _) = await Fetch(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Body) };
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"v2\"");
            return response;
        });
        result.Result.ShouldBe(FeedFetchResult.Updated);
        result.Ics.ShouldBe(Body);
        result.ETag.ShouldBe("\"v2\"");
    }

    [Fact]
    public async Task The_last_etag_is_sent_and_304_means_unchanged()
    {
        var (result, handler) = await Fetch(_ => new HttpResponseMessage(HttpStatusCode.NotModified), etag: "\"v2\"");
        result.Result.ShouldBe(FeedFetchResult.NotModified);
        handler.Last!.Headers.IfNoneMatch.Single().Tag.ShouldBe("\"v2\"");
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "no longer works")]
    [InlineData(HttpStatusCode.InternalServerError, "answered 500")]
    public async Task Failures_say_what_happened_without_the_secret_address(HttpStatusCode status, string expected)
    {
        var (result, _) = await Fetch(_ => new HttpResponseMessage(status));
        result.Result.ShouldBe(FeedFetchResult.Failed);
        var problem = result.Problem!;
        problem.ShouldContain(expected);
        problem.ShouldNotContain("private-abc123");
        problem.ShouldNotContain("example.com");
    }

    [Fact]
    public async Task A_web_page_instead_of_a_calendar_is_refused()
    {
        var (result, _) = await Fetch(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>Sign in</html>") });
        result.Result.ShouldBe(FeedFetchResult.Failed);
        result.Problem!.ShouldContain("doesn't return a calendar");
    }

    [Fact]
    public async Task An_oversized_feed_is_refused()
    {
        var big = "BEGIN:VCALENDAR\r\n" + new string('x', FeedFetcher.MaxBytes);
        var (result, _) = await Fetch(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(big) });
        result.Result.ShouldBe(FeedFetchResult.Failed);
        result.Problem!.ShouldContain("5 MB");
    }

    [Fact]
    public void The_cache_and_local_events_round_trip()
    {
        using var temp = new TempDirectory();
        var db = new IsletDatabase(temp.Paths, NullLogger<IsletDatabase>.Instance, pooling: false);
        db.Initialize();
        var store = new CalendarStore(db);
        var at = new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.Zero);

        store.Cached("f1").ShouldBeNull();
        store.SaveCache(new CachedFeed("f1", Body, "\"v1\"", at.AddDays(-1), at));
        store.Touch("f1", at.AddMinutes(15));
        var cached = store.Cached("f1")!;
        (cached.Ics, cached.ETag, cached.LastModified, cached.FetchedAt).ShouldBe((Body, (string?)"\"v1\"", (DateTimeOffset?)at.AddDays(-1), at.AddMinutes(15)));
        store.RemoveCache("f1");
        store.Cached("f1").ShouldBeNull();

        store.AddLocal(new LocalEvent("l1", "Dentist", at.AddHours(2), at.AddHours(3), false, "Clinic, https://meet.google.com/abc-defg-hij"));
        store.AddLocal(new LocalEvent("l2", "Tomorrow", at.AddDays(1), at.AddDays(1).AddHours(1), false, null));
        var today = store.Local(at, at.AddHours(12));
        today.Single().Title.ShouldBe("Dentist");
        today[0].FeedId.ShouldBeNull();
        today[0].Join!.Service.ShouldBe("Google Meet");
        store.RemoveLocal("l1").ShouldBeTrue();
        store.Local(at, at.AddHours(12)).ShouldBeEmpty();
    }

    [Fact]
    public void Feeds_settings_compare_by_value()
    {
        var a = new CalendarSettings { Feeds = [new CalendarFeed { Id = "x", Name = "Work" }] };
        var b = new CalendarSettings { Feeds = [new CalendarFeed { Id = "x", Name = "Work" }] };
        a.ShouldBe(b);
        (a with { Feeds = [new CalendarFeed { Id = "x", Name = "Home" }] }).ShouldNotBe(b);
        new CalendarFeed { Id = "x" }.SecretName.ShouldBe("calendar/x");
    }
}
