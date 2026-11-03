using System.Globalization;
using System.Text.RegularExpressions;

namespace Islet.Core.Music.Lyrics;

public sealed record LyricLine(TimeSpan Time, string Text);

/// <summary>Lyrics for one track. <see cref="Lines"/> is empty when only plain text exists.</summary>
public sealed record TrackLyrics(IReadOnlyList<LyricLine> Lines, string? Plain, bool Instrumental)
{
    public static TrackLyrics None { get; } = new([], null, false);

    public bool IsSynced => Lines.Count > 0;

    public bool IsEmpty => !IsSynced && string.IsNullOrWhiteSpace(Plain) && !Instrumental;

    /// <summary>The line being sung at <paramref name="position"/>, or null before the first one.</summary>
    public LyricLine? LineAt(TimeSpan position)
    {
        int lo = 0, hi = Lines.Count - 1, found = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (Lines[mid].Time <= position)
            {
                found = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return found < 0 ? null : Lines[found];
    }
}

/// <summary>Parses LRC: "[mm:ss.xx]text", several stamps per line, and an [offset:±ms] tag.</summary>
public static partial class LrcParser
{
    public static IReadOnlyList<LyricLine> Parse(string? lrc)
    {
        if (string.IsNullOrWhiteSpace(lrc))
        {
            return [];
        }

        var offset = TimeSpan.Zero;
        var lines = new List<LyricLine>();
        foreach (var raw in lrc.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var offsetMatch = OffsetTag().Match(line);
            if (offsetMatch.Success)
            {
                // A positive offset makes lyrics appear sooner.
                offset = -TimeSpan.FromMilliseconds(int.Parse(offsetMatch.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture));
                continue;
            }

            var stamps = Stamp().Matches(line);
            if (stamps.Count == 0)
            {
                continue;
            }

            var text = line[(stamps[^1].Index + stamps[^1].Length)..].Trim();
            foreach (Match m in stamps)
            {
                var minutes = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                var seconds = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                var fraction = m.Groups[3].Success ? double.Parse("0." + m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
                lines.Add(new LyricLine(TimeSpan.FromSeconds((minutes * 60) + seconds + fraction), text));
            }
        }

        return [.. lines.Select(l => l with { Time = l.Time + offset < TimeSpan.Zero ? TimeSpan.Zero : l.Time + offset }).OrderBy(l => l.Time)];
    }

    [GeneratedRegex(@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]")]
    private static partial Regex Stamp();

    [GeneratedRegex(@"^\[offset:\s*([+-]?\d+)\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetTag();
}
