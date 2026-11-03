using Islet.Core.Pet;

namespace Islet.Core.Tests.Pet;

public sealed class PetPhysicsTests
{
    private const double Floor = 800;

    private static (double? Impact, List<(double X, double Y)> Path, double Seconds) Fly(PetPhysics physics, double left = 0, double right = 1500)
    {
        var path = new List<(double, double)>();
        for (var t = 0.0; t < 10; t += 1.0 / 60)
        {
            var impact = physics.Step(1.0 / 60, left, right, Floor);
            path.Add((physics.X, physics.Y));
            if (impact is not null)
            {
                return (impact, path, t);
            }
        }

        return (null, path, 10);
    }

    [Fact]
    public void A_throw_arcs_up_then_lands_on_the_floor()
    {
        var physics = new PetPhysics();
        physics.Throw(200, 600, 900, -900);
        var (impact, path, _) = Fly(physics);

        impact.ShouldNotBeNull();
        physics.Flying.ShouldBeFalse();
        physics.Y.ShouldBe(Floor);
        path.Min(p => p.Y).ShouldBeLessThan(600);
        physics.X.ShouldBeGreaterThan(200);
    }

    [Fact]
    public void A_hard_landing_hops_once_and_squashes_more_than_a_soft_one()
    {
        var soft = new PetPhysics();
        soft.Throw(500, 780, 0, 0);
        var softImpact = Fly(soft).Impact!.Value;

        var hard = new PetPhysics();
        hard.Throw(500, 100, 0, 0);
        var (hardImpact, path, _) = Fly(hard);

        // The hop: it rose again after first touching the floor.
        var firstTouch = path.FindIndex(p => p.Y >= Floor);
        path.Skip(firstTouch).Min(p => p.Y).ShouldBeLessThan(Floor);
        PetPhysics.SquashFor(softImpact).ShouldBeLessThan(PetPhysics.SquashFor(hardImpact!.Value) + 0.001);
        PetPhysics.SquashFor(hardImpact.Value).ShouldBeInRange(0.12, 0.45);
    }

    [Fact]
    public void Walls_bounce_it_back_on_screen()
    {
        var physics = new PetPhysics();
        physics.Throw(1400, 500, 3000, -200);
        var (_, path, _) = Fly(physics);
        path.ShouldAllBe(p => p.X >= 0 && p.X <= 1500);
        physics.X.ShouldBeLessThan(1500);
    }

    [Fact]
    public void Release_speed_is_capped()
    {
        var physics = new PetPhysics();
        physics.Throw(0, 0, 30_000, 40_000);
        Math.Sqrt((physics.Vx * physics.Vx) + (physics.Vy * physics.Vy)).ShouldBe(PetPhysics.MaxSpeed, 0.01);
    }

    [Fact]
    public void Release_velocity_comes_from_the_last_moments_of_the_drag()
    {
        var drag = new DragTracker();
        drag.Begin(TimeSpan.Zero, 0, 0);
        for (var i = 1; i <= 20; i++)
        {
            drag.Move(TimeSpan.FromMilliseconds(i * 10), i * 10, -i * 5);
        }

        var (vx, vy) = drag.ReleaseVelocity(TimeSpan.FromMilliseconds(200));
        vx.ShouldBe(1000, 1);
        vy.ShouldBe(-500, 1);
        drag.ReleaseVelocity(TimeSpan.FromMilliseconds(600)).ShouldBe((0.0, 0.0));
    }

    [Fact]
    public void Shaking_counts_but_a_slow_drag_does_not()
    {
        var shake = new DragTracker();
        shake.Begin(TimeSpan.Zero, 500, 500);
        for (var i = 1; i <= 30; i++)
        {
            shake.Move(TimeSpan.FromMilliseconds(i * 20), 500 + (i % 4 < 2 ? 40 : -40), 500);
        }

        shake.Shaken.ShouldBeTrue();

        var slow = new DragTracker();
        slow.Begin(TimeSpan.Zero, 500, 500);
        for (var i = 1; i <= 60; i++)
        {
            // Back and forth, but at most 250 DIP/s.
            slow.Move(TimeSpan.FromMilliseconds(i * 20), 500 + (50 * Math.Sin(i * 0.1)), 500);
        }

        slow.Shaken.ShouldBeFalse();
    }

    [Fact]
    public void Squash_springs_back_within_half_a_second()
    {
#pragma warning disable CA5394
        var pip = new PipAnimator(new Random(1));
#pragma warning restore CA5394
        pip.Squash(0.4);
        pip.Tick(1.0 / 60);
        pip.Pose.BreathY.ShouldBeLessThan(0.75);
        pip.Pose.BreathX.ShouldBeGreaterThan(1.15);
        for (var i = 0; i < 40; i++)
        {
            pip.Tick(1.0 / 60);
        }

        pip.Pose.BreathY.ShouldBe(1, 0.05);
    }
}
