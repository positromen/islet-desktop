using Islet.Core.Pet;

namespace Islet.Core.Tests.Pet;

public sealed class PetPosesTests
{
    [Theory]
    [InlineData("charging", 40, "charger", "charging")]
    [InlineData("battery-full", 100, "victory", "battery-full")]
    [InlineData("battery-low", 18, "droop", "battery-low")]
    [InlineData("battery-low", 6, "shiver", "battery-very-low")]
    public void Battery_moments_get_the_prototypes_poses(string moment, int percent, string clip, string line)
    {
        var reaction = PetPoses.ForBattery(moment, percent);
        (reaction.Clip, reaction.Moment).ShouldBe((clip, line));
    }

    [Theory]
    [InlineData("Stop", null, null, false, "joy")]
    [InlineData("StopFailure", null, null, false, "tantrum")]
    [InlineData("PostToolUseFailure", "Bash", null, false, "tantrum")]
    [InlineData("PermissionRequest", "Bash", null, false, "scared")]
    [InlineData("PreToolUse", "AskUserQuestion", null, false, "scared")]
    [InlineData("PreToolUse", "ExitPlanMode", null, false, "scared")]
    [InlineData("Notification", null, "idle_prompt", false, "scared")]
    public void Agent_events_get_a_pose(string name, string? tool, string? notification, bool interrupt, string clip) =>
        PetPoses.ForAgent(name, tool, notification, interrupt)!.Value.Clip.ShouldBe(clip);

    [Theory]
    [InlineData("PostToolUseFailure", "Bash", true)]
    [InlineData("PreToolUse", "Bash", false)]
    [InlineData("PostToolUse", "Edit", false)]
    [InlineData("SessionStart", null, false)]
    public void Routine_agent_events_and_interrupts_get_no_pose(string name, string? tool, bool interrupt) =>
        PetPoses.ForAgent(name, tool, null, interrupt).ShouldBeNull();

    [Fact]
    public void Decisions_are_victory_or_sorry()
    {
        PetPoses.ForDecision("approved")!.Value.Clip.ShouldBe("victory");
        PetPoses.ForDecision("denied")!.Value.Clip.ShouldBe("sorry");
        PetPoses.ForDecision("terminal").ShouldBeNull();
    }

    [Theory]
    [InlineData(0, "yawn")]
    [InlineData(5, "nap")]
    [InlineData(10, "asleep")]
    [InlineData(60, "sleep")]
    public void Falling_asleep_runs_yawn_nap_asleep_sleep(double seconds, string clip) =>
        PetPoses.SleepStage(seconds).ShouldBe(clip);

    [Fact]
    public void Every_line_exists_and_every_pose_is_in_the_new_art()
    {
        var shinchan = SpriteClipsTests.Load(SpriteClips.ShinChan);
        var classic = SpriteClipsTests.Load(SpriteClips.ShinChanClassic);
        PetReaction[] fixedOnes = [PetPoses.NewTrack, PetPoses.LoudVolume, PetPoses.IslandPeek, PetPoses.Hot, PetPoses.Hover, PetPoses.DoubleClick, PetPoses.Woken];
        var all = PetPoses.Clicks.Concat(PetPoses.IdlePoses).Concat(fixedOnes)
            .Append(PetPoses.ForBattery("charging", 50)).Append(PetPoses.ForBattery("battery-full", 100))
            .Append(PetPoses.ForBattery("battery-low", 15)).Append(PetPoses.ForBattery("battery-low", 5))
            .Append(PetPoses.ForAgent("Stop", null, null, false)!.Value).Append(PetPoses.ForAgent("PostToolUseFailure", null, null, false)!.Value)
            .Append(PetPoses.ForDecision("approved")!.Value).Append(PetPoses.ForDecision("denied")!.Value);
        foreach (var reaction in all)
        {
            shinchan.Clips.ShouldContainKey(reaction.Clip);
            SpriteClips.Resolve(classic, reaction.Clip).ShouldNotBeNull($"classic has no stand-in for {reaction.Clip}");
            if (reaction.Moment is { } moment)
            {
                BubbleLines.Moments.ShouldContain(moment);
            }
        }

        foreach (var stage in new[] { "yawn", "nap", "asleep", "sleep" })
        {
            shinchan.Clips.ShouldContainKey(stage);
            SpriteClips.Resolve(classic, stage).ShouldNotBeNull($"classic has no stand-in for {stage}");
        }
    }

    [Fact]
    public void Clicks_are_six_distinct_poses_each_with_its_own_line()
    {
        PetPoses.Clicks.Count.ShouldBe(6);
        PetPoses.Clicks.Select(c => c.Clip).Distinct().Count().ShouldBe(6);
        PetPoses.Clicks.ShouldAllBe(c => c.Moment != null);
        BubbleLines.For("double-tap", new Random(1)).ShouldStartWith("Buri buri");
    }
}
