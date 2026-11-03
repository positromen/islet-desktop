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
    });

    private static PipPose Pose(double lid = 0, double time = 0) =>
        new(Expressions.For(PipExpression.Neutral), lid, 1, 1, 0, 0, 0, 1, 0, 0, 0, time);

    [Fact]
    public void Every_expression_has_a_clip_the_character_owns()
    {
        foreach (var expression in Enum.GetValues<PipExpression>())
        {
            Character.Clips.ShouldContainKey(SpriteClips.ClipFor(expression, walking: false));
        }
    }

    [Fact]
    public void Idle_holds_its_first_frame_and_blinks_with_the_animator()
    {
        SpriteClips.FrameFor(Character, Pose(lid: 0), PipExpression.Neutral, false, false).ShouldBe(("idle", 0));
        SpriteClips.FrameFor(Character, Pose(lid: 1), PipExpression.Neutral, false, false).ShouldBe(("idle", SpriteClips.BlinkFrame));
        SpriteClips.FrameFor(Character, Pose(lid: 1), PipExpression.Asleep, false, false).ShouldBe(("idle", SpriteClips.BlinkFrame));
    }

    [Fact]
    public void Walking_plays_the_walk_cycle_at_its_fps()
    {
        var frames = Enumerable.Range(0, 12).Select(i => SpriteClips.FrameFor(Character, Pose(time: i / 8.0), PipExpression.Happy, true, false).Frame).ToList();
        frames.ShouldBe([0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5]);
    }

    [Fact]
    public void Moods_pick_their_poses_and_talking_wins_while_standing()
    {
        SpriteClips.FrameFor(Character, Pose(), PipExpression.InLove, false, false).Clip.ShouldBe("flowers");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Dizzy, false, false).Clip.ShouldBe("wiggle");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, false, talking: true).Clip.ShouldBe("talk");
        SpriteClips.FrameFor(Character, Pose(), PipExpression.Happy, walking: true, talking: true).Clip.ShouldBe("walk");
    }

    [Fact]
    public void Shin_chan_is_the_default_and_pip_stays_selectable()
    {
        new PetSettings().Normalized().Character.ShouldBe(SpriteClips.ShinChan);
        new PetSettings { Character = "pip" }.Normalized().Character.ShouldBe(SpriteClips.Pip);
        new PetSettings { Character = "nobody" }.Normalized().Character.ShouldBe(SpriteClips.ShinChan);
    }
}
