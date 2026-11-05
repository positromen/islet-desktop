using System.Globalization;
using System.Text;

namespace Islet.Core.Phone;

/// <summary>
/// PHN-06: a received file's name, made safe. Whatever the phone sends, the result is a plain file
/// name (no folders, no drive, no "..", no reserved device name) that stays inside the target folder.
/// </summary>
public static class SafeNames
{
    public const int MaxLength = 150;

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "CONIN$", "CONOUT$",
    };

    private static readonly HashSet<char> Invalid = [.. Path.GetInvalidFileNameChars(), '/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    public static string Sanitize(string? name)
    {
        var text = (name ?? string.Empty).Normalize(NormalizationForm.FormC);

        // Only the last part of any path counts.
        var cut = text.LastIndexOfAny(['/', '\\']);
        if (cut >= 0)
        {
            text = text[(cut + 1)..];
        }

        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            builder.Append(Invalid.Contains(c) || char.IsControl(c) ? '_' : c);
        }

        var clean = builder.ToString().Trim().TrimEnd('.', ' ');
        while (clean.StartsWith("..", StringComparison.Ordinal))
        {
            clean = clean[1..];
        }

        if (clean.Length == 0 || clean.All(c => c == '.' || c == '_'))
        {
            clean = "file";
        }

        var stem = Path.GetFileNameWithoutExtension(clean);
        var extension = Path.GetExtension(clean);
        if (Reserved.Contains(stem) || Reserved.Contains(clean))
        {
            stem = "_" + stem;
        }

        if (extension.Length > 20)
        {
            extension = string.Empty;
            stem = clean;
        }

        if (stem.Length + extension.Length > MaxLength)
        {
            stem = stem[..Math.Max(1, MaxLength - extension.Length)];
        }

        return stem + extension;
    }

    /// <summary>A sanitized name that doesn't exist yet in <paramref name="folder"/> ("x (2).jpg" and so on).</summary>
    public static string FreePath(string folder, string? name, Func<string, bool>? exists = null)
    {
        exists ??= p => File.Exists(p) || Directory.Exists(p) || File.Exists(p + ".part");
        var safe = Sanitize(name);
        var path = Path.Combine(folder, safe);
        var stem = Path.GetFileNameWithoutExtension(safe);
        var extension = Path.GetExtension(safe);
        for (var n = 2; exists(path); n++)
        {
            path = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{stem} ({n}){extension}"));
        }

        return path;
    }

    /// <summary>True if <paramref name="path"/> resolves inside <paramref name="folder"/> (belt and braces).</summary>
    public static bool IsInside(string folder, string path)
    {
        var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }
}
