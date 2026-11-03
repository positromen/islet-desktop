using Islet.Core.Pet;

namespace Islet.Core.Tests.Pet;

public sealed class SpriteClipsTests
{
    private static readonly SpriteCharacter Character = new("shinchan", 220, 8, new Dictionary<string, SpriteClip>
    {
        ["walk"] = new("walk", 6, 8, true, 171, 236),
        ["idle"] = new("idle", 6, 4, true, 154, 236),
        ["talk"] = new("talk", 6, 8, true, 141, 236),
        ["proud"] = new("proud", 1, 1, false, 196, 236),
        ["lookback"] = new("lookback", 1, 1, false, 165, 241),
        ["flowers"] = new("flowers", 1, 1, false, 277, 264),
        ["surprised"] = new("surprised", 1, 1, false, 180, 239),
        ["wiggle"] = new("wiggle", 1, 1, false, 231, 272),
        ["stand"] = new("stand", 1, 1, false, 155, 236),
        ["alert"] = new("alert", 1, 1, false, 158, 236),
        ["held"] = new("held", 1, 1, false, 205, 268),
        ["sit"] = new("sit", 1, 1, false, 183, 213),
        ["squat"] = new("squat", 1, 1, false, 182, 228),
        ["nap"] = new("nap", 1, 1, false, 202, 207),
        ["drowsy"] = new("drowsy", 1, 1, false, 149, 200),
        ["sleep"] = new("sleep", 1, 1, false, 189, 148),
        ["dance"] = new("dance", 2, 2, true, 205, 268),
    });

    private static PipPose Pose(double lid = 0, double time = 0) =>
        new(Expressions.For(PipExpression.Neutral), lid, 1, 1, 0, 0, 0, 1, 0, 0, 0, time);

    [Fact]
    public void Every_expression_has_a_clip_the_character_owns()
    {
        foreach (var expression in Enum.GetValues<PipExpression>())
        {
            Character.Clips.ShouldContainKey(SpriteClips.ClipFor(expression, PetActivity.Standing));
        }
    }

    [Fact]
    public void Idle_holds_its_first_frame_and_blinks_with_the_animator()
    {
        SpriteClips.FrameFor(Character, Pose(lid: 0), PipExpression.Neutral, PetActivity.Standing).ShouldBe(("idle", 0));
        SpriteClips.FrameFor(Character, Pose(lid: 1), PipExpression.Neutral, PetActivity.Standing).ShouldBe(("idle", SpriteClips.BlinkFrame));
        SpriteClips.FrameFor(Character, Pose(lid: 1), PipExpression.Asleep, PetActivity.Standing).ShouldBe(("sleep", 0));
        SpriteClips.FrameFor(Character, Pose(lid: 1), PipExpression.Sleepy, PetActivity.Standing).ShouldBe(("drowsy", 0));
    }

    [Fact]
    public void Walking_plays_the_walk_cycle_at_its_fps()
    {
        var frames = Enumerable.Range(0, 12).Select(i => SpriteClips.FrameFor(Character, Pose(time: i / 8.0), PipExpression.Happy, PetActivity.Walking).Frame).ToList();
        frames.ShouldBe([0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5]);
    }

    [Fact]
    public void Moods_and_activities_pick_their_art()
    {
        SpriteClips.FrameFor(Character, Pose(), PipExpression.InLove, PetActivity.Standing).Clip.ShouldBe("flowers");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Dizzy, PetActivity.Standing).Clip.ShouldBe("wiggle");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Talking).Clip.ShouldBe("talk");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Held).Clip.ShouldBe("held");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Landing).Clip.ShouldBe("squat");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Sitting).Clip.ShouldBe("sit");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Sleepy, PetActivity.Napping).Clip.ShouldBe("nap");
        SpriteClips.FrameFor(Character, Pose(time: 0.6), PipExpression.Happy, PetActivity.Dancing).ShouldBe(("dance", 1));
    }

    [Fact]
    public void A_character_without_sleep_art_sleeps_in_the_closed_eyes_idle_frame()
    {
        var plain = Character with { Clips = Character.Clips.Where(c => c.Key is not ("sleep" or "drowsy")).ToDictionary() };
        SpriteClips.FrameFor(plain, Pose(lid: 1), PipExpression.Asleep, PetActivity.Standing).ShouldBe(("idle", SpriteClips.BlinkFrame));
    }

    [Fact]
    public void Shin_chan_is_the_default_and_pip_stays_selectable()
    {
        new PetSettings().Normalized().Character.ShouldBe(SpriteClips.ShinChan);
        new PetSettings { Character = "pip" }.Normalized().Character.ShouldBe(SpriteClips.Pip);
        new PetSettings { Character = "nobody" }.Normalized().Character.ShouldBe(SpriteClips.ShinChan);
    }
}
