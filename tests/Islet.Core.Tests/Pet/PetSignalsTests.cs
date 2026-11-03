using Islet.Core.Pet;

namespace Islet.Core.Tests.Pet;

public sealed class PetSignalsTests
{
    private const double Fps = 60;

    // A kick every 0.5 s (120 BPM): a sharp attack that decays over ~150 ms, over a little noise.
    private static float[] Frame(double t, bool kicks, double noise = 0.03)
    {
        var sinceKick = t % 0.5;
        var kick = kicks ? Math.Exp(-sinceKick / 0.06) * 0.8 : 0;
        var level = (float)(noise + kick);
        return [level, level, (float)noise, (float)noise, (float)noise];
    }

    [Fact]
    public void Finds_the_beats_of_a_120_bpm_track_within_60_ms()
    {
        var detector = new BeatDetector();
        var beats = new List<double>();
        for (var i = 0; i < Fps * 10; i++)
        {
            var t = i / Fps;
            if (detector.Feed(t, Frame(t, kicks: true)))
            {
                beats.Add(t);
            }
        }

        // After a second of warm-up every kick is found, close to where it lands.
        var expected = Enumerable.Range(2, 18).Select(k => k * 0.5).ToList();
        foreach (var kick in expected)
        {
            beats.ShouldContain(b => Math.Abs(b - kick) <= 0.06, $"kick at {kick:0.0} s");
        }

        beats.Count(b => b >= 1).ShouldBeLessThanOrEqualTo(expected.Count + 1);
    }

    [Fact]
    public void Silence_and_steady_noise_have_no_beats()
    {
        var silent = new BeatDetector();
        var steady = new BeatDetector();
        var any = false;
        for (var i = 0; i < Fps * 5; i++)
        {
            var t = i / Fps;
            any |= silent.Feed(t, [0f, 0f, 0f, 0f, 0f]);
            any |= steady.Feed(t, Frame(t, kicks: false, noise: 0.4));
        }

        any.ShouldBeFalse();
    }

    [Fact]
    public void Battery_moments()
    {
        BatteryReactions.For(null, new(15, false)).ShouldBe("battery-low");
        BatteryReactions.For(null, new(80, false)).ShouldBeNull();
        BatteryReactions.For(new(25, false), new(19, false)).ShouldBe("battery-low");
        BatteryReactions.For(new(19, false), new(18, false)).ShouldBeNull();
        BatteryReactions.For(new(18, false), new(18, true)).ShouldBe("charging");
        BatteryReactions.For(new(99, true), new(100, true)).ShouldBe("battery-full");
        BatteryReactions.IsLow(new(10, true)).ShouldBeFalse();
    }

    [Fact]
    public void Gets_hot_after_30_s_above_85_percent_and_cools_after_10_s_below_70()
    {
        var heat = new HeatTracker();
        for (var s = 0; s <= 25; s += 5)
        {
            heat.Feed(TimeSpan.FromSeconds(s), 95);
        }

        heat.Hot.ShouldBeFalse();
        heat.Feed(TimeSpan.FromSeconds(30), 92).ShouldBeTrue();
        heat.Hot.ShouldBeTrue();

        heat.Feed(TimeSpan.FromSeconds(35), 75);
        heat.Feed(TimeSpan.FromSeconds(60), 78);
        heat.Hot.ShouldBeTrue();
        heat.Feed(TimeSpan.FromSeconds(65), 40);
        heat.Feed(TimeSpan.FromSeconds(75), 40).ShouldBeTrue();
        heat.Hot.ShouldBeFalse();
    }

    [Fact]
    public void A_short_spike_is_not_hot()
    {
        var heat = new HeatTracker();
        heat.Feed(TimeSpan.Zero, 99);
        heat.Feed(TimeSpan.FromSeconds(20), 99);
        heat.Feed(TimeSpan.FromSeconds(25), 50);
        heat.Feed(TimeSpan.FromSeconds(45), 99);
        heat.Hot.ShouldBeFalse();
    }
}
