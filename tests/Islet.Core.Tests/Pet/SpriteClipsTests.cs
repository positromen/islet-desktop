using Islet.Core.Pet;

namespace Islet.Core.Tests.Pet;

public sealed class SpriteClipsTests
{
    private static readonly SpriteCharacter Character = new("shinchan", 220, 8, Clips());

    private static Dictionary<string, SpriteClip> Clips()
    {
        var clips = new Dictionary<string, SpriteClip>
        {
            ["walk"] = new("walk", 6, 8, true, 171, 236),
            ["idle"] = new("idle", 6, 4, true, 154, 236),
            ["talk"] = new("talk", 6, 8, true, 141, 236),
            ["dance"] = new("dance", 2, 2, true, 224, 249),
        };
        foreach (var pose in (string[])["proud", "lookback", "flowers", "wiggle", "stand", "jump", "crouch", "laugh", "sassy", "surprised", "joyjump", "sit", "nap", "drowsy", "sleep", "peek", "tongue", "victory", "kamen", "panic", "cry", "eat", "climb", "love", "dizzy", "shiver", "think", "apologize", "sparkle", "yawn"])
        {
            clips[pose] = new(pose, 1, 1, false, 160, 230);
        }

        return clips;
    }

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
        SpriteClips.FrameFor(Character, Pose(), PipExpression.InLove, PetActivity.Standing).Clip.ShouldBe("love");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Dizzy, PetActivity.Standing).Clip.ShouldBe("dizzy");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Talking).Clip.ShouldBe("talk");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Held).Clip.ShouldBe("jump");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Landing).Clip.ShouldBe("crouch");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Sitting).Clip.ShouldBe("sit");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Sleepy, PetActivity.Napping).Clip.ShouldBe("nap");
        SpriteClips.FrameFor(Character, Pose(time: 0.6), PipExpression.Happy, PetActivity.Dancing).ShouldBe(("dance", 1));
    }

    [Fact]
    public void Reactions_show_while_standing_but_not_mid_walk_or_mid_air()
    {
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Standing, "victory").Clip.ShouldBe("victory");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Walking, "victory").Clip.ShouldBe("walk");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Falling, "victory").Clip.ShouldBe("jump");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, PetActivity.Standing, "nope").Clip.ShouldBe("idle");
        SpriteClips.Reactions.ShouldAllBe(r => Character.Clips.ContainsKey(r));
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
