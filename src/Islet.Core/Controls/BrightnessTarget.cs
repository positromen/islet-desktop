namespace Islet.Core.Controls;

/// <summary>
/// CTL-05: a screen whose brightness Islet can (or can't) set. Level is 0–100. An unsupported
/// screen stays listed, disabled, with the reason.
/// </summary>
public sealed record BrightnessTarget(string Id, string Name, bool BuiltIn, int Level, bool Supported, string? Reason);

public static class BrightnessScale
{
    /// <summary>DDC/CI reports its own range (often 0–100, sometimes 0–255): map it to percent.</summary>
    public static int ToPercent(uint value, uint min, uint max) =>
        max <= min ? 0 : (int)Math.Round(100.0 * (Math.Clamp(value, min, max) - min) / (max - min));

    public static uint FromPercent(int percent, uint min, uint max) =>
        max <= min ? min : (uint)Math.Round(min + ((max - min) * Math.Clamp(percent, 0, 100) / 100.0));
}
