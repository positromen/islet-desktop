using Islet.Core.Pet;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Pet;

public sealed class MoodEngineTests
{
    private readonly FakeTimeProvider _time = new();

    private PetMood Run(MoodEngine engine, double seconds, double step = 0.5)
    {
        for (var t = 0.0; t < seconds; t += step)
        {
            _time.Advance(TimeSpan.FromSeconds(step));
            engine.Tick();
        }

        return engine.Mood;
    }

    [Fact]
    public void Happy_is_the_resting_mood()
    {
        var engine = new MoodEngine(_time);
        Run(engine, 30).ShouldBe(PetMood.Happy);
    }

    [Theory]
    [InlineData(PetSignal.CursorNear, PetMood.Curious)]
    [InlineData(PetSignal.MusicStarted, PetMood.Excited)]
    [InlineData(PetSignal.AgentSuccess, PetMood.Excited)]
    [InlineData(PetSignal.Shaken, PetMood.Dizzy)]
    public void One_off_signals_reach_their_mood_and_fade_back_to_happy(PetSignal signal, PetMood mood)
    {
        var engine = new MoodEngine(_time);
        Run(engine, 5);
        engine.Push(signal);
        engine.Mood.ShouldBe(mood);
        Run(engine, 90).ShouldBe(PetMood.Happy);
    }

    [Theory]
    [InlineData(PetSignal.Typing, PetMood.Focused)]
    [InlineData(PetSignal.AgentWorking, PetMood.Focused)]
    [InlineData(PetSignal.UserIdle, PetMood.Sleepy)]
    [InlineData(PetSignal.LowBattery, PetMood.Sleepy)]
    [InlineData(PetSignal.HighCpu, PetMood.Dizzy)]
    public void Ongoing_signals_build_up_to_their_mood(PetSignal signal, PetMood mood)
    {
        var engine = new MoodEngine(_time);
        Run(engine, 5);
        engine.Hold(signal, on: true);
        Run(engine, 60).ShouldBe(mood);
        engine.Hold(signal, on: false);
        Run(engine, 300).ShouldBe(PetMood.Happy);
    }

    [Fact]
    public void Petting_several_times_means_in_love()
    {
        var engine = new MoodEngine(_time);
        Run(engine, 5);
        engine.Push(PetSignal.Petted);
        engine.Mood.ShouldNotBe(PetMood.InLove);
        for (var i = 0; i < 4; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(0.5));
            engine.Push(PetSignal.Petted);
        }

        Run(engine, 4).ShouldBe(PetMood.InLove);
    }

    [Fact]
    public void Moods_do_not_flicker_at_the_threshold()
    {
        var engine = new MoodEngine(_time);
        Run(engine, 5);
        var changes = 0;
        var last = engine.Mood;
        for (var i = 0; i < 120; i++)
        {
            // Two moods nudged in turn, hovering around the threshold.
            engine.Push(i % 2 == 0 ? PetSignal.CursorNear : PetSignal.MusicStarted);
            _time.Advance(TimeSpan.FromSeconds(0.5));
            if (engine.Tick() != last)
            {
                changes++;
                last = engine.Mood;
            }
        }

        // 60 s with a 4 s minimum dwell allows at most 15 changes; hysteresis keeps it far lower.
        changes.ShouldBeLessThan(6);
    }

    [Fact]
    public void Developer_force_shows_a_mood_at_once()
    {
        var engine = new MoodEngine(_time);
        engine.Force(PetMood.InLove);
        engine.Mood.ShouldBe(PetMood.InLove);
        Run(engine, 120).ShouldBe(PetMood.Happy);
    }

    [Fact]
    public void Behaviour_varies_over_ten_minutes_and_never_repeats_three_times()
    {
#pragma warning disable CA5394
        var picker = new BehaviourPicker(new Random(42));
#pragma warning restore CA5394
        var needs = new PetNeeds();
        var elapsed = TimeSpan.Zero;
        while (elapsed < TimeSpan.FromMinutes(10))
        {
            var (behaviour, duration) = picker.Next(PetMood.Happy, needs, cursorNear: elapsed.TotalSeconds % 90 < 20);
            var seconds = behaviour == PetBehaviour.Wander ? 12 : duration.TotalSeconds;
            needs.Tick(seconds, behaviour);
            elapsed += TimeSpan.FromSeconds(seconds);
        }

        var history = picker.History;
        history.Distinct().Count().ShouldBeGreaterThanOrEqualTo(4);
        for (var i = 2; i < history.Count; i++)
        {
            (history[i] == history[i - 1] && history[i] == history[i - 2]).ShouldBeFalse();
        }
    }

    [Fact]
    public void A_tired_sleepy_pet_naps_more_than_a_fresh_happy_one()
    {
        var tired = new PetNeeds();
        tired.Tick(60 * 12, PetBehaviour.Wander);
        var fresh = new PetNeeds();
#pragma warning disable CA5394
        var picker = new BehaviourPicker(new Random(1));
#pragma warning restore CA5394
        picker.Utility(PetBehaviour.Nap, PetMood.Sleepy, tired, false).ShouldBeGreaterThan(picker.Utility(PetBehaviour.Nap, PetMood.Happy, fresh, false) * 5);
        picker.Utility(PetBehaviour.Sit, PetMood.Focused, fresh, false).ShouldBeGreaterThan(picker.Utility(PetBehaviour.Sit, PetMood.Happy, fresh, false));
    }
}
