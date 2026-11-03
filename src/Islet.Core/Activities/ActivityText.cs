namespace Islet.Core.Activities;

/// <summary>
/// The island's peek line is one line. Tool output, error text and reply previews can hold line
/// breaks and long runs, so they're flattened here: the first line that has text, whitespace
/// collapsed, cut with an ellipsis.
/// </summary>
public static class ActivityText
{
    public const int DefaultMax = 80;

    public static string? OneLine(string? text, int max = DefaultMax)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return text is null ? null : string.Empty;
        }

        var first = text.Split('\n').Select(l => l.Trim()).First(l => l.Length > 0);
        var collapsed = string.Join(' ', first.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var more = text.Trim().Length > first.Length;
        if (collapsed.Length > max)
        {
            return collapsed[..(max - 1)].TrimEnd() + "…";
        }

        return more ? collapsed + " …" : collapsed;
    }
}
