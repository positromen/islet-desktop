namespace Islet.Core.Controls;

public enum VolumeKey
{
    Up,
    Down,
    Mute,
}

/// <summary>
/// CTL-14: the three keys the opt-in hook takes over. Every other key passes through untouched,
/// and only these virtual-key codes are ever looked at.
/// </summary>
public static class VolumeKeys
{
    public const int VkVolumeMute = 0xAD;
    public const int VkVolumeDown = 0xAE;
    public const int VkVolumeUp = 0xAF;

    public static VolumeKey? For(int virtualKey) => virtualKey switch
    {
        VkVolumeUp => VolumeKey.Up,
        VkVolumeDown => VolumeKey.Down,
        VkVolumeMute => VolumeKey.Mute,
        _ => null,
    };

    /// <summary>A key press's volume change on the 0–1 scale (Windows also steps 2% by default).</summary>
    public static float Step(VolumeKey key, int stepPercent) => key switch
    {
        VolumeKey.Up => stepPercent / 100f,
        VolumeKey.Down => -stepPercent / 100f,
        _ => 0,
    };
}
