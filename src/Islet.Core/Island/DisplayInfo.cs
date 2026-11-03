namespace Islet.Core.Island;

/// <summary>A rectangle in physical pixels (virtual-screen coordinates).</summary>
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;

    public int Height => Bottom - Top;

    public bool Contains(PixelRect other) =>
        other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom;
}

/// <summary>One display. <see cref="Scale"/> is DPI / 96 (1.25 at 125%).</summary>
public sealed record DisplayInfo(string DeviceName, PixelRect Bounds, PixelRect WorkArea, double Scale, bool IsPrimary);
