namespace Islet.Core.Pet;

/// <summary>One sprite clip from a character's pet.json.</summary>
public sealed record SpriteClip(string Name, int Frames, double Fps, bool Loop, int Width, int Height);

/// <summary>A sprite character: its clips and the pixel height of the character inside each frame.</summary>
public sealed record SpriteCharacter(string Id, int CharacterHeight, int Pad, IReadOnlyDictionary<string, SpriteClip> Clips);

/// <summary>
/// Which frame of which clip the sprite character shows for a pose. Idle holds its first frame
/// and blinks with the animator's blink (the strip's closed-eyes frame); asleep holds the
/// closed-eyes frame; walking plays the walk cycle; each mood has its own pose.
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

    public static string ClipFor(PipExpression expression, bool walking) => walking ? Walk : expression switch
    {
        PipExpression.Curious or PipExpression.Worried => "lookback",
        PipExpression.Focused or PipExpression.Grin => "proud",
        PipExpression.Excited => "surprised",
        PipExpression.InLove => "flowers",
        PipExpression.Dizzy => "wiggle",
        _ => Idle,
    };

    public static (string Clip, int Frame) FrameFor(SpriteCharacter character, PipPose pose, PipExpression expression, bool walking, bool talking)
    {
        ArgumentNullException.ThrowIfNull(character);
        var name = talking && !walking && character.Clips.ContainsKey(Talk) ? Talk : ClipFor(expression, walking);
        if (!character.Clips.TryGetValue(name, out var clip))
        {
            clip = character.Clips[Idle];
            name = Idle;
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
