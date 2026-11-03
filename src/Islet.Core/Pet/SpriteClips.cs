namespace Islet.Core.Pet;

/// <summary>One sprite clip from a character's pet.json.</summary>
public sealed record SpriteClip(string Name, int Frames, double Fps, bool Loop, int Width, int Height);

/// <summary>A sprite character: its clips and the pixel height of the character inside each frame.</summary>
public sealed record SpriteCharacter(string Id, int CharacterHeight, int Pad, IReadOnlyDictionary<string, SpriteClip> Clips);

/// <summary>
/// Which frame of which clip the sprite character shows for a pose. Idle holds its first frame
/// and blinks with the animator's blink (the strip's closed-eyes frame); sleepy and asleep have
/// their own poses (a character without them falls back to the closed-eyes idle frame); walking plays the walk cycle; held, landing, sitting and dancing have their
/// own art; each mood has its own pose.
/// </summary>
public static class SpriteClips
{
    public const string ShinChan = "shinchan";
    public const string Pip = "pip";

    public const string Walk = "walk";
    public const string Idle = "idle";
    public const string Talk = "talk";

    /// <summary>Index of the closed-eyes frame in the idle strip.</summary>
    public const int BlinkFrame = 5;

    public static string ClipFor(PipExpression expression, PetActivity activity) => activity switch
    {
        PetActivity.Walking => Walk,
        PetActivity.Talking => Talk,
        PetActivity.Held or PetActivity.Falling => "held",
        PetActivity.Landing => "squat",
        PetActivity.Sitting => "sit",
        PetActivity.Napping => "nap",
        PetActivity.Dancing => "dance",
        _ => expression switch
        {
            PipExpression.Curious => "lookback",
            PipExpression.Worried => "alert",
            PipExpression.Focused => "proud",
            PipExpression.Grin => "stand",
            PipExpression.Excited => "surprised",
            PipExpression.InLove => "flowers",
            PipExpression.Dizzy => "wiggle",
            PipExpression.Sleepy => "drowsy",
            PipExpression.Asleep => "sleep",
            _ => Idle,
        },
    };

    public static (string Clip, int Frame) FrameFor(SpriteCharacter character, PipPose pose, PipExpression expression, PetActivity activity)
    {
        ArgumentNullException.ThrowIfNull(character);
        var name = ClipFor(expression, activity);
        if (!character.Clips.TryGetValue(name, out var clip))
        {
            // A character without that art falls back to its mood pose, then to idle.
            var standing = ClipFor(expression, PetActivity.Standing);
            name = character.Clips.ContainsKey(standing) ? standing : Idle;
            clip = character.Clips[name];
        }

        if (name == Idle)
        {
            // Blinks, sleepy and asleep all close the lids past half way.
            return (name, pose.Lid >= 0.5 && clip.Frames > BlinkFrame ? BlinkFrame : 0);
        }

        var frame = (int)Math.Floor(pose.Time * clip.Fps);
        return (name, clip.Loop ? frame % clip.Frames : Math.Min(frame, clip.Frames - 1));
    }
}
