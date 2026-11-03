using Islet.Core.Pet;

namespace Islet.Core.Tests.Pet;

public sealed class PettingTests
{
    private static int Pets(PettingDetector detector, IEnumerable<(double Seconds, double X)> path) =>
        path.Count(p => detector.Feed(TimeSpan.FromSeconds(p.Seconds), p.X));

    // Strokes of the given width, one direction change every half period.
    private static IEnumerable<(double, double)> Stroke(double width, double period, double seconds)
    {
        for (var t = 0.0; t < seconds; t += 0.02)
        {
            var phase = t % period / period;
            yield return (t, 100 + (width * (phase < 0.5 ? phase * 2 : 2 - (phase * 2))));
        }
    }

    [Fact]
    public void Stroking_back_and_forth_pets()
    {
        var detector = new PettingDetector();
        Pets(detector, Stroke(width: 40, period: 0.6, seconds: 3)).ShouldBeGreaterThanOrEqualTo(4);
    }

    [Fact]
    public void Passing_over_or_jitter_does_not_pet()
    {
        var pass = new PettingDetector();
        Pets(pass, Enumerable.Range(0, 50).Select(i => (i * 0.02, 50.0 + (i * 4)))).ShouldBe(0);

        var jitter = new PettingDetector();
        Pets(jitter, Stroke(width: 5, period: 0.2, seconds: 3)).ShouldBe(0);

        var slow = new PettingDetector();
        Pets(slow, Stroke(width: 40, period: 4, seconds: 12)).ShouldBe(0);
    }

    [Fact]
    public void Leaving_starts_over()
    {
        var detector = new PettingDetector();
        Pets(detector, Stroke(40, 0.6, 0.35)).ShouldBe(0);
        detector.Reset();
        Pets(detector, Stroke(40, 0.6, 0.35)).ShouldBe(0);
    }

    [Fact]
    public void Typing_rate_counts_presses_per_second_over_ten_seconds()
    {
        var rate = new TypingRate();
        double last = 0;
        long events = 0;
        for (var s = 0; s <= 12; s++)
        {
            last = rate.Feed(TimeSpan.FromSeconds(s), events);
            events += 8; // 4 presses a second (down + up each)
        }

        last.ShouldBe(4, 0.01);
        TypingRate.IsTyping(last).ShouldBeTrue();

        for (var s = 13; s <= 30; s++)
        {
            last = rate.Feed(TimeSpan.FromSeconds(s), events);
            events += 2; // one press a second
        }

        TypingRate.IsTyping(last).ShouldBeFalse();
    }
}
