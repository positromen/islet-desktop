using Islet.Core.Phone;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Phone;

public sealed class TransferSessionTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public void A_session_has_a_six_digit_pin_and_a_long_url_safe_token()
    {
        var session = new TransferSession(TransferDirection.Receive, _time);
        session.Pin.Length.ShouldBe(6);
        session.Pin.ShouldAllBe(c => char.IsAsciiDigit(c));
        session.Token.Length.ShouldBeGreaterThanOrEqualTo(32);
        session.Token.ShouldAllBe(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_');
        new TransferSession(TransferDirection.Receive, _time).Token.ShouldNotBe(session.Token);
    }

    [Fact]
    public void Five_wrong_pins_lock_the_session_even_for_the_right_one()
    {
        var session = new TransferSession(TransferDirection.Receive, _time);
        var wrong = session.Pin == "000000" ? "111111" : "000000";
        for (var i = 1; i < TransferSession.MaxPinAttempts; i++)
        {
            session.CheckPin(wrong).ShouldBe(PinCheck.Wrong);
        }

        session.CheckPin(wrong).ShouldBe(PinCheck.Locked);
        session.CheckPin(session.Pin).ShouldBe(PinCheck.Locked);
        session.IsOpen.ShouldBeFalse();
        session.TokenMatches(session.Token).ShouldBeFalse();
    }

    [Fact]
    public void A_brute_force_over_all_pins_never_gets_through()
    {
        var session = new TransferSession(TransferDirection.Receive, _time);
        var hits = 0;
        for (var guess = 0; guess < 1_000; guess++)
        {
            if (session.CheckPin(guess.ToString("D6", System.Globalization.CultureInfo.InvariantCulture)) == PinCheck.Ok)
            {
                hits++;
            }
        }

        // Only the first five guesses (000000–000004) are ever judged; after them the session is locked.
        var inFirstFive = int.Parse(session.Pin, System.Globalization.CultureInfo.InvariantCulture) < TransferSession.MaxPinAttempts;
        hits.ShouldBe(inFirstFive ? 1 : 0);
        session.WrongPins.ShouldBeLessThanOrEqualTo(TransferSession.MaxPinAttempts);
        if (!inFirstFive)
        {
            session.Locked.ShouldBeTrue();
        }
    }

    [Fact]
    public void The_right_pin_grants_a_key_and_the_session_ends_after_ten_minutes()
    {
        var session = new TransferSession(TransferDirection.Send, _time);
        session.CheckPin($" {session.Pin} ").ShouldBe(PinCheck.Ok);
        var key = session.GrantAccess();
        session.HasAccess(key).ShouldBeTrue();
        session.HasAccess("made-up").ShouldBeFalse();
        session.HasAccess(null).ShouldBeFalse();

        _time.Advance(TransferSession.Lifetime - TimeSpan.FromSeconds(1));
        session.TokenMatches(session.Token).ShouldBeTrue();
        _time.Advance(TimeSpan.FromSeconds(1));
        session.IsOpen.ShouldBeFalse();
        session.HasAccess(key).ShouldBeFalse();
        session.CheckPin(session.Pin).ShouldBe(PinCheck.Closed);
    }

    [Fact]
    public void Closing_ends_everything_at_once()
    {
        var session = new TransferSession(TransferDirection.Receive, _time);
        var key = session.GrantAccess();
        session.Close();
        session.TokenMatches(session.Token).ShouldBeFalse();
        session.HasAccess(key).ShouldBeFalse();
    }

    [Fact]
    public void Oversize_files_and_sessions_are_refused_and_released_room_is_reusable()
    {
        var session = new TransferSession(TransferDirection.Receive, _time, new TransferLimits(MaxFileBytes: 100, MaxSessionBytes: 150));
        session.Reserve(101).ShouldNotBeNull();
        session.Reserve(-1).ShouldNotBeNull();
        session.Reserve(100).ShouldBeNull();
        session.Reserve(60).ShouldNotBeNull();
        session.Release(100);
        session.Reserve(60).ShouldBeNull();
        session.Reserved.ShouldBe(60);
    }

    [Theory]
    [InlineData("photo.jpg", "photo.jpg")]
    [InlineData(@"..\..\Windows\win.ini", "win.ini")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData(@"C:\Users\me\secret.txt", "secret.txt")]
    [InlineData("a/b\\c.txt", "c.txt")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("report.pdf.", "report.pdf")]
    [InlineData("..", "file")]
    [InlineData("", "file")]
    [InlineData(null, "file")]
    [InlineData("what?.png", "what_.png")]
    [InlineData("tab\there.txt", "tab_here.txt")]
    [InlineData("..hidden", ".hidden")]
    public void Names_are_made_safe(string? sent, string expected) =>
        SafeNames.Sanitize(sent).ShouldBe(expected);

    [Fact]
    public void A_long_name_keeps_its_extension_and_every_result_stays_in_the_folder()
    {
        var name = SafeNames.Sanitize(new string('a', 400) + ".mp4");
        name.Length.ShouldBe(SafeNames.MaxLength);
        name.ShouldEndWith(".mp4");

        var folder = Path.Combine(Path.GetTempPath(), "islet-inbox");
        foreach (var hostile in new[] { @"..\x", "../../x", @"\\server\share\x", "C:x", "x\0y" })
        {
            SafeNames.IsInside(folder, SafeNames.FreePath(folder, hostile, _ => false)).ShouldBeTrue();
        }
    }

    [Fact]
    public void A_name_already_taken_gets_a_number()
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\in\a.jpg", @"C:\in\a (2).jpg" };
        SafeNames.FreePath(@"C:\in", "a.jpg", taken.Contains).ShouldBe(@"C:\in\a (3).jpg");
    }
}
