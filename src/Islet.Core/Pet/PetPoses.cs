namespace Islet.Core.Pet;

/// <summary>
/// Pet v2: the prototype's trigger table (docs/plans/pet-v2.md), mapped to Islet's real events.
/// Pose names are the new Shin-chan's; the classic set and Pip resolve them through
/// <see cref="SpriteClips.Aliases"/>. Lines are BubbleLines moments.
/// </summary>
public static class PetPoses
{
    /// <summary>Below this the low-battery droop becomes a shiver.</summary>
    public const int VeryLowBattery = 10;

    /// <summary>A battery moment from <see cref="BatteryReactions"/>: plugged in, full, low or very low.</summary>
    public static PetReaction ForBattery(string moment, int percent) => moment switch
    {
        "charging" => new("charger", "charging", 3),
        "battery-full" => new("victory", "battery-full", 2.5),
        _ when percent < VeryLowBattery => new("shiver", "battery-very-low", 3.5),
        _ => new("droop", "battery-low", 3),
    };

    /// <summary>
    /// A Claude Code hook event: done = a jump for joy, a failure = a tantrum, needing the owner
    /// (a permission, a question, a plan) = scared. Everything else has no pose of its own.
    /// </summary>
    public static PetReaction? ForAgent(string name, string? toolName, string? notificationType, bool isInterrupt) => name switch
    {
        "Stop" => new("joy", "agent-done", 3),
        "StopFailure" => new("tantrum", "agent-error", 3),
        "PostToolUseFailure" when !isInterrupt => new("tantrum", "tool-failed", 2.5),
        "PermissionRequest" => new("scared", "agent-input", 3),
        "PreToolUse" when toolName is "AskUserQuestion" or "ExitPlanMode" => new("scared", "agent-input", 3),
        "Notification" when notificationType is "permission_prompt" or "idle_prompt" or "agent_needs_input" or "elicitation_dialog" => new("scared", "agent-input", 3),
        _ => null,
    };

    /// <summary>The owner's answer on a decision card (AgentDecisions.OutcomeOf).</summary>
    public static PetReaction? ForDecision(string outcome) => outcome switch
    {
        "approved" => new("victory", "approved", 2.5),
        "denied" => new("sorry", "denied", 2.5),
        _ => null,
    };

    public static readonly PetReaction NewTrack = new("excited", null, 1.6);

    public static readonly PetReaction MusicPaused = new("droop", "music-paused", 2.2);

    public static readonly PetReaction LoudVolume = new("dizzy2", "too-loud", 2.5);

    public static readonly PetReaction IslandPeek = new("wave", null, 1.6);

    public static readonly PetReaction Hot = new("sweat", "hot", 3);

    public static readonly PetReaction Hover = new("love", null, 1.4);

    public static readonly PetReaction DoubleClick = new("wiggle", "double-tap", 1.8);

    public static readonly PetReaction Woken = new("surprised", "woke", 2);

    /// <summary>A click: one of six, each with its own line.</summary>
    public static IReadOnlyList<PetReaction> Clicks { get; } =
    [
        new("laugh", "tap-laugh", 1.6),
        new("tongue", "tap-tongue", 1.6),
        new("victory", "tap-victory", 1.6),
        new("kamen", "tap-kamen", 1.6),
        new("joy", "tap-joy", 1.4),
        new("excited", "tap-excited", 1.6),
    ];

    /// <summary>
    /// Idle moments while he has nothing else to do: a pose for a few seconds, some with a line.
    /// Walking, sitting and napping stay the picker's own behaviours.
    /// </summary>
    public static IReadOnlyList<PetReaction> IdlePoses { get; } =
    [
        new("sassy", "idle-sassy", 3),
        new("eating", "idle-eating", 3.5),
        new("flowers", "idle-flowers", 3),
        new("kamen", "idle-kamen", 2.5),
        new("think", null, 3),
        new("laugh", null, 2),
        new("tongue", null, 2),
        new("wiggle", "double-tap", 2),
        new("peek", null, 2.5),
        new("crouch", null, 2.5),
    ];

    /// <summary>Falling asleep: a yawn, a nap, nodding off, then sound asleep with the Z's.</summary>
    public static string SleepStage(double secondsAsleep) => secondsAsleep switch
    {
        < 3 => "yawn",
        < 8 => "nap",
        < 14 => "asleep",
        _ => "sleep",
    };
}
