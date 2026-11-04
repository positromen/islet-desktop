using System.Globalization;
using System.Text;

namespace Islet.Core.Clipboard;

public enum ClipboardKind
{
    Text = 1,
    Link = 2,
    Image = 3,
    Files = 4,
}

/// <summary>
/// TLS-03: one thing that was copied. Text and links keep their characters, images their PNG bytes,
/// file drops only their paths (never the files). Never logged: <see cref="Describe"/> is the only
/// form that may reach a log ("text, 42 chars").
/// </summary>
public sealed record ClipboardContent
{
    /// <summary>Longer text is cut here (a copied book chapter doesn't need to live in the history).</summary>
    public const int MaxTextChars = 100_000;

    /// <summary>Larger images aren't kept (a 4K screenshot as PNG is ~8 MB).</summary>
    public const int MaxImageBytes = 12 * 1024 * 1024;

    private ClipboardContent(ClipboardKind kind, string? text, byte[]? png, IReadOnlyList<string>? files)
    {
        Kind = kind;
        Text = text;
        Png = png;
        Files = files;
    }

    public ClipboardKind Kind { get; }

    /// <summary>Text and links.</summary>
    public string? Text { get; }

    /// <summary>Images, as PNG.</summary>
    public byte[]? Png { get; }

    /// <summary>File drops: full paths.</summary>
    public IReadOnlyList<string>? Files { get; }

    /// <summary>Text, or a link when it is a single web address.</summary>
    public static ClipboardContent? FromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (text.Length > MaxTextChars)
        {
            text = text[..MaxTextChars];
        }

        return new ClipboardContent(IsLink(text) ? ClipboardKind.Link : ClipboardKind.Text, text, null, null);
    }

    public static ClipboardContent? FromImage(byte[]? png) =>
        png is { Length: > 0 and <= MaxImageBytes } ? new ClipboardContent(ClipboardKind.Image, null, png, null) : null;

    public static ClipboardContent? FromFiles(IEnumerable<string>? paths)
    {
        var list = paths?.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return list is { Count: > 0 } ? new ClipboardContent(ClipboardKind.Files, null, null, list) : null;
    }

    /// <summary>A single http(s) address, nothing around it.</summary>
    public static bool IsLink(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= 2048 && !trimmed.Any(char.IsWhiteSpace)
            && Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.Host.Contains('.', StringComparison.Ordinal);
    }

    /// <summary>What may be logged or announced: the type and size, never the content.</summary>
    public string Describe() => Kind switch
    {
        ClipboardKind.Text => string.Create(CultureInfo.InvariantCulture, $"text, {Text!.Length} chars"),
        ClipboardKind.Link => "link",
        ClipboardKind.Image => string.Create(CultureInfo.InvariantCulture, $"image, {Png!.Length / 1024} KB"),
        _ => Files!.Count == 1 ? "1 file" : string.Create(CultureInfo.InvariantCulture, $"{Files.Count} files"),
    };

    /// <summary>What search matches: the text, or the file names.</summary>
    public string SearchText => Kind switch
    {
        ClipboardKind.Text or ClipboardKind.Link => Text!,
        ClipboardKind.Files => string.Join(' ', Files!.Select(Path.GetFileName)),
        _ => string.Empty,
    };

    /// <summary>The stored form (before encryption): one kind byte, then the body.</summary>
    public byte[] ToBytes()
    {
        var body = Kind switch
        {
            ClipboardKind.Image => Png!,
            ClipboardKind.Files => Encoding.UTF8.GetBytes(string.Join('\n', Files!)),
            _ => Encoding.UTF8.GetBytes(Text!),
        };
        var bytes = new byte[body.Length + 1];
        bytes[0] = (byte)Kind;
        body.CopyTo(bytes, 1);
        return bytes;
    }

    public static ClipboardContent? FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 2)
        {
            return null;
        }

        var body = bytes[1..];
        return (ClipboardKind)bytes[0] switch
        {
            ClipboardKind.Text or ClipboardKind.Link => FromText(Encoding.UTF8.GetString(body)),
            ClipboardKind.Image => FromImage(body.ToArray()),
            ClipboardKind.Files => FromFiles(Encoding.UTF8.GetString(body).Split('\n')),
            _ => null,
        };
    }
}
