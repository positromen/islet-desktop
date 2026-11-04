using Islet.Core.Calendar;

namespace Islet.Core.Tests.Calendar;

public sealed class JoinLinksTests
{
    [Theory]
    [InlineData("Join: https://meet.google.com/abc-defg-hij", "Google Meet", "https://meet.google.com/abc-defg-hij")]
    [InlineData("Click here to join the meeting<https://teams.microsoft.com/l/meetup-join/19%3ameeting_abc%40thread.v2/0?context=%7b%22Tid%22%7d>", "Teams", "https://teams.microsoft.com/l/meetup-join/19%3ameeting_abc%40thread.v2/0?context=%7b%22Tid%22%7d")]
    [InlineData("https://teams.live.com/meet/9876543210", "Teams", "https://teams.live.com/meet/9876543210")]
    [InlineData("Zoom: https://us02web.zoom.us/j/81234567890?pwd=AbCd123.", "Zoom", "https://us02web.zoom.us/j/81234567890?pwd=AbCd123")]
    [InlineData("https://zoom.us/my/siddhesh", "Zoom", "https://zoom.us/my/siddhesh")]
    public void Meeting_links_are_recognised(string text, string service, string url)
    {
        var link = JoinLinks.Find(text)!;
        link.Service.ShouldBe(service);
        link.Url.OriginalString.ShouldBe(url);
    }

    [Theory]
    [InlineData("https://meet.google.com.evil.example/abc-defg-hij")]
    [InlineData("http://meet.google.com/abc-defg-hij")]
    [InlineData("https://zoom.us.evil.example/j/123")]
    [InlineData("Room 4B, second floor")]
    [InlineData(null)]
    public void Look_alikes_plain_http_and_plain_text_are_not_links(string? text) => JoinLinks.Find(text).ShouldBeNull();

    [Fact]
    public void The_url_field_wins_over_the_description() =>
        JoinLinks.Find("https://zoom.us/j/111", null, "https://meet.google.com/abc-defg-hij")!.Service.ShouldBe("Zoom");

    [Theory]
    [InlineData("webcal://calendar.example.com/feed.ics", "https://calendar.example.com/feed.ics")]
    [InlineData("  https://calendar.google.com/calendar/ical/x/private-y/basic.ics ", "https://calendar.google.com/calendar/ical/x/private-y/basic.ics")]
    public void Feed_addresses_are_made_https(string text, string expected) => FeedAddress.Normalize(text)!.ToString().ShouldBe(expected);

    [Theory]
    [InlineData("https://calendar.google.com/calendar/ical/en.indian%23holiday%40group.v.calendar.google.com/public/basic.ics", true)]
    [InlineData("https://calendar.google.com/calendar/ical/en.hinduism%23holiday%40group.v.calendar.google.com/public/basic.ics", true)]
    [InlineData("https://calendar.google.com/calendar/ical/someone%40gmail.com/private-abc123/basic.ics", false)]
    [InlineData("https://outlook.office365.com/owa/calendar/abc/calendar.ics", false)]
    public void Google_holiday_calendars_are_recognised(string address, bool holiday) =>
        FeedAddress.IsHolidayCalendar(new Uri(address)).ShouldBe(holiday);

    [Theory]
    [InlineData("http://calendar.example.com/feed.ics")]
    [InlineData("ftp://example.com/x.ics")]
    [InlineData("not a url")]
    [InlineData("")]
    public void Insecure_or_broken_feed_addresses_are_refused(string text) => FeedAddress.Normalize(text).ShouldBeNull();
}
