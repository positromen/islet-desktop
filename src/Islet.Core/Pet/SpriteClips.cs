namespace Islet.Core.Pet;

/// <summary>One sprite clip from a character's pet.json.</summary>
public sealed record SpriteClip(string Name, int Frames, double Fps, bool Loop, int Width, int Height);

/// <summary>A sprite character: its clips and the pixel height of the character inside each frame.</summary>
public sealed record SpriteCharacter(string Id, int CharacterHeight, int Pad, IReadOnlyDictionary<string, SpriteClip> Clips);

/// <summary>
/// Which frame of which clip the sprite character shows for a pose.
/// - The names are the prototype's poses ("Islet Top and Pet": laptop, charger, scared, joy, …).
/// - The classic Shin-chan set uses older names; <see cref="Aliases"/> maps between the two, so one
///   behaviour drives both.
/// - Walking plays the walk cycle, dancing the dance cycle, and held, falling, landing and sitting
///   have their own art.
/// - Idle holds its first frame and blinks on a strip's closed-eyes frame when the character has one.
/// </summary>
public static class SpriteClips
{
    public const string ShinChan = "shinchan";
    public const string ShinChanClassic = "shinchan-classic";
    public const string Pip = "pip";

    public const string Walk = "walk";
    public const string Idle = "idle";
    public const string Talk = "talk";

    /// <summary>Index of the closed-eyes frame in an idle strip (the classic set has one).</summary>
    public const int BlinkFrame = 5;

    /// <summary>One-shot reactions the controller can play by name (PET-27 and friends).</summary>
    public static IReadOnlyList<string> Reactions { get; } =
        ["laugh", "tongue", "victory", "kamen", "joy", "excited", "wiggle", "eating", "flowers", "peek", "yawn",
         "scared", "tantrum", "sorry", "sweat", "charger", "droop", "shiver", "surprised", "wave", "dizzy2", "music", "laptop", "think"];

    /// <summary>
    /// Stand-ins for a pose a character doesn't have, in order: new names fall back to the classic
    /// set's, and old names used by older code fall forward to the new set's.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> Aliases { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["scared"] = ["panic"],
        ["tantrum"] = ["cry"],
        ["joy"] = ["joyjump"],
        ["eating"] = ["eat"],
        ["sorry"] = ["apologize"],
        ["excited"] = ["sparkle"],
        ["laptop"] = ["sassy"],
        ["charger"] = ["victory"],
        ["droop"] = ["drowsy"],
        ["sweat"] = ["panic"],
        ["wave"] = ["laugh"],
        ["jumpUp"] = ["jump"],
        ["dizzy2"] = ["dizzy"],
        ["asleep"] = ["drowsy", "nap"],
        ["music"] = ["kamen"],
        ["panic"] = ["scared"],
        ["cry"] = ["tantrum"],
        ["joyjump"] = ["joy"],
        ["eat"] = ["eating"],
        ["apologize"] = ["sorry"],
        ["sparkle"] = ["excited"],
        ["drowsy"] = ["yawn"],
        ["lookback"] = ["surprised"],
        ["proud"] = ["victory"],
        ["stand"] = [Idle],
    };

    public static string ClipFor(PipExpression expression, PetActivity activity) => activity switch
    {
        PetActivity.Walking => Walk,
        PetActivity.Talking => Talk,

        // The owner's favourite: lifted he reaches up, thrown he flies, and he lands sitting down.
        PetActivity.Held => "jumpUp",
        PetActivity.Falling => "jump",
        PetActivity.Landing => "sit",
        PetActivity.Sitting => "sit",
        PetActivity.Napping => "nap",
        PetActivity.Dancing => "dance",
        _ => ForMood(expression),
    };

    /// <summary>The standing pose for a mood (also what Talking shows on a character without a talk strip).</summary>
    public static string ForMood(PipExpression expression) => expression switch
    {
        PipExpression.Curious => "think",
        PipExpression.Worried => "scared",
        PipExpression.Focused => "laptop",
        PipExpression.Grin => "victory",
        PipExpression.Excited => "excited",
        PipExpression.InLove => "love",
        PipExpression.Dizzy => "dizzy",
        PipExpression.Sleepy => "yawn",
        PipExpression.Asleep => "sleep",
        _ => Idle,
    };

    /// <summary>The clip a character actually has for <paramref name="name"/> (itself or an alias), or null.</summary>
    public static string? Resolve(SpriteCharacter character, string name)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (character.Clips.ContainsKey(name))
        {
            return name;
        }

        return Aliases.TryGetValue(name, out var stand) ? stand.FirstOrDefault(character.Clips.ContainsKey) : null;
    }

    /// <summary>
    /// The frame to show. A <paramref name="reaction"/> clip wins while standing still on the ground
    /// (never mid-walk or mid-air); a missing clip falls back to an alias, the mood pose, then idle.
    /// </summary>
    public static (string Clip, int Frame) FrameFor(SpriteCharacter character, PipPose pose, PipExpression expression, PetActivity activity, string? reaction = null)
    {
        ArgumentNullException.ThrowIfNull(character);
        var wanted = reaction is not null && activity is PetActivity.Standing or PetActivity.Talking ? reaction : ClipFor(expression, activity);
        var name = Resolve(character, wanted)
            ?? Resolve(character, ForMood(expression))
            ?? Idle;
        var clip = character.Clips[name];
        if (name == Idle)
        {
            // Blinks, sleepy and asleep all close the lids past half way.
            return (name, pose.Lid >= 0.5 && clip.Frames > BlinkFrame ? BlinkFrame : 0);
        }

        var frame = (int)Math.Floor(pose.Time * clip.Fps);
        return (name, clip.Loop ? frame % clip.Frames : Math.Min(frame, clip.Frames - 1));
    }
}
