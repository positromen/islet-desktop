using Islet.Core.Pet;
using Islet.Core.Settings;

namespace Islet.Core.Tests.Pet;

public sealed class PipAnimatorTests
{
    private const double Frame = 1.0 / 60;

    private static PipAnimator Make(int seed = 1) => new(new Random(seed));

    private static void Run(PipAnimator pip, double seconds, Action<PipPose>? each = null)
    {
        for (var t = 0.0; t < seconds; t += Frame)
        {
            pip.Tick(Frame);
            each?.Invoke(pip.Pose);
        }
    }

    [Fact]
    public void Every_expression_has_a_preset_and_moods_look_different()
    {
        var faces = Enum.GetValues<PipExpression>().Select(Expressions.For).ToList();
        faces.Distinct().Count().ShouldBe(faces.Count);
    }

    [Fact]
    public void Breathing_is_three_percent_at_a_quarter_hertz()
    {
        var pip = Make();
        var max = 0.0;
        var min = 2.0;
        Run(pip, 4, p =>
        {
            max = Math.Max(max, p.BreathY);
            min = Math.Min(min, p.BreathY);
        });
        max.ShouldBe(1 + PipAnimator.BreathAmount, 0.001);
        min.ShouldBe(1 - PipAnimator.BreathAmount, 0.001);
    }

    [Fact]
    public void Blinks_come_every_three_to_seven_seconds()
    {
        var pip = Make(seed: 7);
        var starts = new List<double>();
        var t = 0.0;
        var closing = false;
        Run(pip, 60, p =>
        {
            t += Frame;
            if (p.Lid > 0.5 && !closing)
            {
                starts.Add(t);
            }

            closing = p.Lid > 0.5;
        });
        starts.Count.ShouldBeInRange(8, 20);
        var gaps = starts.Zip(starts.Skip(1), (a, b) => b - a).ToList();
        gaps.ShouldAllBe(g => g >= PipAnimator.MinBlinkGap - 0.1 && g <= PipAnimator.MaxBlinkGap + PipAnimator.BlinkSeconds + 0.1);
    }

    [Fact]
    public void Idle_pip_is_not_busy_between_blinks()
    {
        var pip = Make();
        pip.Tick(0.1);
        pip.Busy.ShouldBeFalse();
        pip.NextBlinkIn.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Expression_changes_ease_in_over_a_quarter_second()
    {
        var pip = Make();
        Run(pip, 0.5);
        pip.SetExpression(PipExpression.Happy);
        pip.Busy.ShouldBeTrue();
        pip.Tick(PipAnimator.BlendSeconds / 2);
        pip.Pose.Face.Smile.ShouldBeInRange(Expressions.For(PipExpression.Neutral).Smile, Expressions.For(PipExpression.Happy).Smile);
        Run(pip, PipAnimator.BlendSeconds);
        pip.Pose.Face.Smile.ShouldBe(Expressions.For(PipExpression.Happy).Smile, 0.0001);
    }

    [Fact]
    public void Walking_alternates_the_feet_and_bobs()
    {
        var pip = Make();
        pip.Walking = true;
        var left = 0.0;
        var right = 0.0;
        var bob = 0.0;
        Run(pip, 1, p =>
        {
            left = Math.Max(left, p.LeftFootLift);
            right = Math.Max(right, p.RightFootLift);
            bob = Math.Min(bob, p.Bob);
            (p.LeftFootLift > 0 && p.RightFootLift > 0).ShouldBeFalse();
        });
        left.ShouldBe(PipAnimator.FootLift, 0.05);
        right.ShouldBe(PipAnimator.FootLift, 0.05);
        bob.ShouldBeLessThan(-1);
        pip.Busy.ShouldBeTrue();
    }

    [Fact]
    public void Closed_eye_faces_never_blink_open()
    {
        var pip = Make();
        pip.SetExpression(PipExpression.Asleep);
        Run(pip, 1);
        Run(pip, 20, p => p.Lid.ShouldBe(1));
    }

    [Fact]
    public void Pet_settings_clamp_scale_opacity_and_sleep()
    {
        var pet = new PetSettings { ScalePercent = 10, OpacityPercent = 500, SleepAfterMinutes = 0 }.Normalized();
        pet.ScalePercent.ShouldBe(PetSettings.MinScale);
        pet.OpacityPercent.ShouldBe(PetSettings.MaxOpacity);
        pet.SleepAfterMinutes.ShouldBe(1);
        new IsletSettings { Pet = null! }.Normalized().Pet.ShouldNotBeNull();
    }

    [Fact]
    public void A_working_agent_doesnt_keep_full_rate_frames_running()
    {
        var pip = Make();
        Run(pip, 1);
        pip.SproutPulsing = true;
        Run(pip, 0.2);
        pip.Pose.SproutGlow.ShouldBeGreaterThan(0);
        pip.Tick(0.05);
        pip.Busy.ShouldBeFalse();
    }
}
