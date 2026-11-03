using Islet.Core.Motion;

namespace Islet.Core.Tests.Motion;

public class SpringTests
{
    private const double Frame = 1.0 / 60;

    private static (double Peak, double Seconds) Run(Spring spring, double maxSeconds = 5)
    {
        var peak = spring.Value;
        var elapsed = 0.0;
        while (!spring.IsAtRest && elapsed < maxSeconds)
        {
            spring.Step(Frame);
            elapsed += Frame;
            peak = Math.Max(peak, spring.Value);
        }

        return (peak, elapsed);
    }

    [Theory]
    [InlineData(0.30, 0.86)]
    [InlineData(0.45, 1.00)]
    [InlineData(0.50, 0.70)]
    [InlineData(0.40, 1.50)]
    public void Settles_exactly_on_the_target(double response, double damping)
    {
        var spring = new Spring(0, new SpringParameters(response, damping));
        spring.SetTarget(100);

        var (_, seconds) = Run(spring);

        spring.IsAtRest.ShouldBeTrue();
        spring.Value.ShouldBe(100);
        seconds.ShouldBeLessThan(3);
    }

    [Fact]
    public void Critically_damped_never_overshoots()
    {
        var spring = new Spring(0, SpringParameters.Smooth);
        spring.SetTarget(100);

        Run(spring).Peak.ShouldBeLessThanOrEqualTo(100.0001);
    }

    [Fact]
    public void Overdamped_never_overshoots()
    {
        var spring = new Spring(0, new SpringParameters(0.4, 1.5));
        spring.SetTarget(100);

        Run(spring).Peak.ShouldBeLessThanOrEqualTo(100.0001);
    }

    [Theory]
    [InlineData(0.50, 0.70)] // Bouncy: ~4.6% overshoot
    [InlineData(0.30, 0.86)] // Snappy: ~0.5% overshoot
    public void Overshoot_matches_the_damping_ratio(double response, double damping)
    {
        var spring = new Spring(0, new SpringParameters(response, damping));
        spring.SetTarget(100);
        var expected = 100 * (1 + Math.Exp(-damping * Math.PI / Math.Sqrt(1 - (damping * damping))));

        Run(spring).Peak.ShouldBe(expected, tolerance: 0.3);
    }

    [Fact]
    public void Smooth_is_mostly_there_in_half_a_second()
    {
        var spring = new Spring(0, SpringParameters.Smooth);
        spring.SetTarget(100);

        for (var i = 0; i < 30; i++)
        {
            spring.Step(Frame);
        }

        spring.Value.ShouldBeGreaterThan(85);
    }

    [Fact]
    public void Retargeting_mid_flight_keeps_the_velocity()
    {
        var spring = new Spring(0, SpringParameters.Smooth);
        spring.SetTarget(100);
        for (var i = 0; i < 10; i++)
        {
            spring.Step(Frame);
        }

        var before = (spring.Value, spring.Velocity);
        spring.SetTarget(0);

        spring.Value.ShouldBe(before.Value);
        spring.Velocity.ShouldBe(before.Velocity);
        spring.Velocity.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Same_result_regardless_of_frame_rate()
    {
        var at60 = new Spring(0, SpringParameters.Snappy);
        var at144 = new Spring(0, SpringParameters.Snappy);
        at60.SetTarget(50);
        at144.SetTarget(50);

        for (var i = 0; i < 12; i++)
        {
            at60.Step(1.0 / 60);
        }

        for (var i = 0; i < 12 * 144 / 60; i++)
        {
            at144.Step(1.0 / 144);
        }

        at144.Value.ShouldBe(at60.Value, tolerance: 0.5);
    }

    [Fact]
    public void A_stalled_frame_is_capped()
    {
        var spring = new Spring(0, SpringParameters.Smooth);
        spring.SetTarget(100);

        spring.Step(5);

        spring.Value.ShouldBeLessThan(100);
        spring.IsAtRest.ShouldBeFalse();
    }

    [Fact]
    public void Snap_stops_immediately()
    {
        var spring = new Spring(0, SpringParameters.Smooth);
        spring.SetTarget(100);
        spring.Step(Frame);

        spring.Snap(42);

        spring.IsAtRest.ShouldBeTrue();
        spring.Value.ShouldBe(42);
    }

    [Fact]
    public void Set_is_at_rest_only_when_every_spring_is()
    {
        var set = new SpringSet();
        var a = set.Add(new Spring(0, SpringParameters.Smooth));
        set.Add(new Spring(5, SpringParameters.Smooth));
        set.IsAtRest.ShouldBeTrue();

        a.SetTarget(10);

        set.IsAtRest.ShouldBeFalse();
        set.SnapAll();
        set.IsAtRest.ShouldBeTrue();
        a.Value.ShouldBe(10);
    }
}
