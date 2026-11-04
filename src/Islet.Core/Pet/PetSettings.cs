namespace Islet.Core.Pet;

/// <summary>PET-05/06/28/16: Pip's settings section.</summary>
public sealed record PetSettings
{
    public const int MinScale = 50;
    public const int MaxScale = 200;
    public const int MinOpacity = 20;
    public const int MaxOpacity = 100;

    public bool Visible { get; set; } = true;

    /// <summary>
    /// Which character lives on the taskbar: "shinchan" (the prototype's poses, the owner's choice),
    /// "shinchan-classic" (the first sprite set) or "pip" (the vector rig).
    /// </summary>
    public string Character { get; set; } = SpriteClips.ShinChan;

    /// <summary>PET-05: 50–200% of the 64 DIP default height.</summary>
    public int ScalePercent { get; set; } = 100;

    /// <summary>PET-06: 20–100%, applied live.</summary>
    public int OpacityPercent { get; set; } = 100;

    /// <summary>PET-28: minutes without input before Pip falls asleep.</summary>
    public int SleepAfterMinutes { get; set; } = 5;

    /// <summary>PET-16: typing rate from Raw Input event counts (never key identities). Off until switched on.</summary>
    public bool TypingRateEnabled { get; set; }

    /// <summary>Chirps (Find My Pet) and other small sounds.</summary>
    public bool Sounds { get; set; } = true;

    public PetSettings Normalized() => this with
    {
        Character = Character is SpriteClips.Pip or SpriteClips.ShinChanClassic ? Character : SpriteClips.ShinChan,
        ScalePercent = Math.Clamp(ScalePercent, MinScale, MaxScale),
        OpacityPercent = Math.Clamp(OpacityPercent, MinOpacity, MaxOpacity),
        SleepAfterMinutes = Math.Clamp(SleepAfterMinutes, 1, 60),
    };
}
