using Islet.Core.Pet;

namespace Islet.Core.Tests.Pet;

public sealed class PoseMotionTests
{
    [Fact]
    public void Poses_get_the_prototypes_motions()
    {
        PoseMotions.For("laptop").ShouldBe(new PoseMotion(MotionKind.Bob, 1.6));
        PoseMotions.For("charger").ShouldBe(new PoseMotion(MotionKind.Bob, 1.2));
        PoseMotions.For("scared").ShouldBe(new PoseMotion(MotionKind.Shake, 0.22));
        PoseMotions.For("joy").ShouldBe(new PoseMotion(MotionKind.Jump, 0.7));
        PoseMotions.For("sleep").Kind.ShouldBe(MotionKind.Breath);
        PoseMotions.For("idle").ShouldBe(PoseMotion.Still);
    }

    [Fact]
    public void A_bob_rises_three_px_of_a_68_px_pet_at_half_period_and_returns()
    {
        var bob = new PoseMotion(MotionKind.Bob, 1);
        PoseMotions.At(bob, 0).Lift.ShouldBe(0, 1e-9);
        PoseMotions.At(bob, 0.5).Lift.ShouldBe(3.0 / 68, 1e-9);
        PoseMotions.At(bob, 1).Lift.ShouldBe(0, 1e-9);
        PoseMotions.At(bob, 7.5).Lift.ShouldBe(3.0 / 68, 1e-9);
    }

    [Fact]
    public void A_jump_squats_then_rises_24_px_and_lands_squashed()
    {
        var jump = new PoseMotion(MotionKind.Jump, 1);
        var squat = PoseMotions.At(jump, 0.12);
        (squat.Lift < 0, squat.StretchY).ShouldBe((true, 0.9));
        PoseMotions.At(jump, 0.45).Lift.ShouldBe(24.0 / 68, 1e-9);
        PoseMotions.At(jump, 0.8).StretchY.ShouldBe(0.96, 1e-9);
        PoseMotions.At(jump, 1).ShouldBe(MotionFrame.Rest);
    }

    [Fact]
    public void Shakes_sways_and_wiggles_tilt_both_ways()
    {
        var shake = new PoseMotion(MotionKind.Shake, 1);
        PoseMotions.At(shake, 0.25).TiltDegrees.ShouldBe(-3, 1e-9);
        PoseMotions.At(shake, 0.75).TiltDegrees.ShouldBe(3, 1e-9);
        PoseMotions.At(new PoseMotion(MotionKind.Sway, 1), 0).TiltDegrees.ShouldBe(-4, 1e-9);
        PoseMotions.At(new PoseMotion(MotionKind.Wiggle, 1), 0.75).TiltDegrees.ShouldBe(7, 1e-9);
    }

    [Fact]
    public void Breathing_stretches_three_and_a_half_percent() =>
        PoseMotions.At(new PoseMotion(MotionKind.Breath, 2), 1).StretchY.ShouldBe(1.035, 1e-9);
}
