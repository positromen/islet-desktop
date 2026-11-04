using System.Text.Json;
using Islet.Core.Pet;

namespace Islet.Core.Tests.Pet;

public sealed class SpriteClipsTests
{
    private static readonly string PetsFolder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Islet.App", "Assets", "Pets");

    /// <summary>The real character from the repo's pet.json, as SpriteVisual reads it.</summary>
    internal static SpriteCharacter Load(string id)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(PetsFolder, id, "pet.json")));
        var clips = doc.RootElement.GetProperty("clips").EnumerateObject().ToDictionary(
            c => c.Name,
            c => new SpriteClip(c.Name, c.Value.GetProperty("frames").GetInt32(), c.Value.GetProperty("fps").GetDouble(), c.Value.GetProperty("loop").GetBoolean(), c.Value.GetProperty("width").GetInt32(), c.Value.GetProperty("height").GetInt32()));
        return new SpriteCharacter(id, doc.RootElement.GetProperty("height").GetInt32(), doc.RootElement.GetProperty("pad").GetInt32(), clips);
    }

    private static readonly SpriteCharacter ShinChan = Load(SpriteClips.ShinChan);
    private static readonly SpriteCharacter Classic = Load(SpriteClips.ShinChanClassic);

    private static PipPose Pose(double lid = 0, double time = 0) =>
        new(Expressions.For(PipExpression.Neutral), lid, 1, 1, 0, 0, 0, 1, 0, 0, 0, time);

    public static TheoryData<string> Characters => new(SpriteClips.ShinChan, SpriteClips.ShinChanClassic);

    [Theory]
    [MemberData(nameof(Characters))]
    public void Every_mood_activity_and_reaction_resolves_to_art_the_character_has(string id)
    {
        var character = Load(id);
        foreach (var expression in Enum.GetValues<PipExpression>())
        {
            SpriteClips.Resolve(character, SpriteClips.ForMood(expression)).ShouldNotBeNull($"{id}: mood {expression}");
        }

        foreach (var activity in Enum.GetValues<PetActivity>().Where(a => a != PetActivity.Talking))
        {
            SpriteClips.Resolve(character, SpriteClips.ClipFor(PipExpression.Neutral, activity)).ShouldNotBeNull($"{id}: activity {activity}");
        }

        foreach (var reaction in SpriteClips.Reactions)
        {
            SpriteClips.Resolve(character, reaction).ShouldNotBeNull($"{id}: reaction {reaction}");
        }
    }

    [Fact]
    public void The_new_set_has_the_prototypes_poses_and_cycles()
    {
        ShinChan.Clips["dance"].Frames.ShouldBe(6);
        ShinChan.Clips["dance"].Loop.ShouldBeTrue();
        ShinChan.Clips["walk"].Frames.ShouldBe(2);
        foreach (var pose in (string[])["laptop", "charger", "scared", "joy", "tantrum", "sweat", "love", "droop", "shiver", "sorry", "victory", "music", "wave", "sit", "jumpUp", "jump", "sleep", "asleep", "nap", "yawn"])
        {
            ShinChan.Clips.ShouldContainKey(pose);
        }
    }

    [Fact]
    public void Lifted_thrown_and_landed_he_reaches_up_flies_and_sits_down()
    {
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Happy, PetActivity.Held).Clip.ShouldBe("jumpUp");
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Happy, PetActivity.Falling).Clip.ShouldBe("jump");
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Happy, PetActivity.Landing).Clip.ShouldBe("sit");
        SpriteClips.FrameFor(Classic, Pose(), PipExpression.Happy, PetActivity.Held).Clip.ShouldBe("jump");
    }

    [Fact]
    public void Moods_pick_their_poses()
    {
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Focused, PetActivity.Standing).Clip.ShouldBe("laptop");
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Worried, PetActivity.Standing).Clip.ShouldBe("scared");
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.InLove, PetActivity.Standing).Clip.ShouldBe("love");
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Asleep, PetActivity.Standing).Clip.ShouldBe("sleep");
        SpriteClips.FrameFor(Classic, Pose(), PipExpression.Worried, PetActivity.Standing).Clip.ShouldBe("panic");
    }

    [Fact]
    public void The_dance_and_walk_step_every_200_ms()
    {
        Enumerable.Range(0, 7).Select(i => SpriteClips.FrameFor(ShinChan, Pose(time: (i * 0.2) + 0.01), PipExpression.Happy, PetActivity.Dancing).Frame)
            .ShouldBe([0, 1, 2, 3, 4, 5, 0]);
        Enumerable.Range(0, 4).Select(i => SpriteClips.FrameFor(ShinChan, Pose(time: (i * 0.2) + 0.01), PipExpression.Happy, PetActivity.Walking).Frame)
            .ShouldBe([0, 1, 0, 1]);
    }

    [Fact]
    public void Talking_without_a_talk_strip_keeps_the_mood_pose()
    {
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Happy, PetActivity.Talking).Clip.ShouldBe("idle");
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Focused, PetActivity.Talking).Clip.ShouldBe("laptop");
        SpriteClips.FrameFor(Classic, Pose(), PipExpression.Happy, PetActivity.Talking).Clip.ShouldBe("talk");
    }

    [Fact]
    public void Reactions_win_on_the_ground_only_and_old_names_still_work()
    {
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Happy, PetActivity.Standing, "charger").Clip.ShouldBe("charger");
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Happy, PetActivity.Walking, "charger").Clip.ShouldBe("walk");
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Happy, PetActivity.Standing, "joyjump").Clip.ShouldBe("joy");
        SpriteClips.FrameFor(Classic, Pose(), PipExpression.Happy, PetActivity.Standing, "joy").Clip.ShouldBe("joyjump");
        SpriteClips.FrameFor(ShinChan, Pose(), PipExpression.Happy, PetActivity.Standing, "nope").Clip.ShouldBe("idle");
    }

    [Fact]
    public void Classic_idle_blinks_on_its_closed_eyes_frame_and_the_new_one_has_none()
    {
        SpriteClips.FrameFor(Classic, Pose(lid: 1), PipExpression.Neutral, PetActivity.Standing).ShouldBe(("idle", SpriteClips.BlinkFrame));
        SpriteClips.FrameFor(ShinChan, Pose(lid: 1), PipExpression.Neutral, PetActivity.Standing).ShouldBe(("idle", 0));
    }

    [Fact]
    public void Settings_keep_a_known_character()
    {
        new PetSettings().Normalized().Character.ShouldBe(SpriteClips.ShinChan);
        new PetSettings { Character = "pip" }.Normalized().Character.ShouldBe(SpriteClips.Pip);
        new PetSettings { Character = "shinchan-classic" }.Normalized().Character.ShouldBe(SpriteClips.ShinChanClassic);
        new PetSettings { Character = "nobody" }.Normalized().Character.ShouldBe(SpriteClips.ShinChan);
    }
}
