using System.Globalization;

namespace Islet.Core.Tools;

/// <summary>TLS-18: voice memo file names, and what a rename may be.</summary>
public static class MemoNames
{
    public const string Extension = ".m4a";

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>"Memo 2026-11-05 11.40.m4a" for a recording started at that local time.</summary>
    public static string ForNew(DateTimeOffset localStart) =>
        string.Create(CultureInfo.InvariantCulture, $"Memo {localStart:yyyy-MM-dd HH.mm}{Extension}");

    /// <summary>
    /// The file name a rename to <paramref name="wanted"/> gives (".m4a" kept, spaces trimmed), or
    /// null with <paramref name="problem"/> saying why it can't be used.
    /// </summary>
    public static string? Rename(string wanted, out string? problem)
    {
        var name = (wanted ?? string.Empty).Trim();
        if (name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^Extension.Length].TrimEnd();
        }

        name = name.TrimEnd('.', ' ');
        problem = name switch
        {
            "" => "Type a name first.",
            _ when name.Length > 100 => "That name is too long.",
            _ when name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains('/', StringComparison.Ordinal) || name.Contains('\\', StringComparison.Ordinal) => "Names can't contain \\ / : * ? \" < > |",
            _ when Reserved.Contains(name) => "Windows reserves that name.",
            _ => null,
        };
        return problem is null ? name + Extension : null;
    }
}
