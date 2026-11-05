using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Islet.Core.Agents.Usage;

/// <summary>One Claude Code reply's token use (a reply written over several lines appears once per line, with one key).</summary>
public sealed record UsageReply(string Key, DateTimeOffset At, string Model, string Project, long Input, long Output, long CacheWrite5m, long CacheWrite1h, long CacheRead)
{
    public long Total => Input + Output + CacheWrite5m + CacheWrite1h + CacheRead;
}

/// <summary>
/// AGT-19: reads token use from Claude Code's transcript lines (~/.claude/projects/*/*.jsonl). The
/// format is undocumented, so anything unexpected is skipped, never fatal. Only the timestamp,
/// model, message and request ids, usage and cwd are looked at; message content is never read.
/// </summary>
public static class TranscriptUsage
{
    /// <summary>The usage in one line, or null when the line isn't an assistant reply with usage.</summary>
    public static UsageReply? Parse(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || !line.Contains("\"usage\"", StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "type") != "assistant"
                || !root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object
                || !message.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var model = Text(message, "model");
            if (string.IsNullOrEmpty(model) || model.StartsWith('<'))
            {
                return null; // "<synthetic>": Claude Code's own placeholder replies, no API call behind them.
            }

            if (Text(root, "timestamp") is not { } stamp || !DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
            {
                return null;
            }

            var id = Text(message, "id") ?? Text(root, "uuid");
            if (id is null)
            {
                return null;
            }

            var key = $"{id}:{Text(root, "requestId")}";
            long write5m, write1h;
            if (usage.TryGetProperty("cache_creation", out var creation) && creation.ValueKind == JsonValueKind.Object)
            {
                write5m = Number(creation, "ephemeral_5m_input_tokens");
                write1h = Number(creation, "ephemeral_1h_input_tokens");
            }
            else
            {
                write5m = Number(usage, "cache_creation_input_tokens");
                write1h = 0;
            }

            return new UsageReply(key, at.ToUniversalTime(), model, ProjectName(Text(root, "cwd")),
                Number(usage, "input_tokens"), Number(usage, "output_tokens"), write5m, write1h, Number(usage, "cache_read_input_tokens"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads whole lines from <paramref name="offset"/>; a last line without its newline (still being
    /// written) is left for next time. Returns the replies and the offset to resume from.
    /// </summary>
    public static (List<UsageReply> Replies, long Offset) ReadFrom(Stream stream, long offset)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var replies = new List<UsageReply>();
        if (offset > stream.Length)
        {
            offset = 0; // The file was replaced or truncated: read it again (keys keep it from counting twice).
        }

        stream.Seek(offset, SeekOrigin.Begin);
        var buffer = new byte[1 << 16];
        using var pending = new MemoryStream();
        var consumed = offset;
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            var start = 0;
            for (var i = 0; i < read; i++)
            {
                if (buffer[i] != (byte)'\n')
                {
                    continue;
                }

                pending.Write(buffer, start, i - start);
                if (Parse(Encoding.UTF8.GetString(pending.GetBuffer(), 0, (int)pending.Length)) is { } reply)
                {
                    replies.Add(reply);
                }

                consumed += pending.Length + 1;
                pending.SetLength(0);
                start = i + 1;
            }

            pending.Write(buffer, start, read - start);
        }

        return (replies, consumed);
    }

    /// <summary>The project's folder name ("islet" for D:\…\islet); "(none)" without one.</summary>
    public static string ProjectName(string? cwd)
    {
        if (string.IsNullOrWhiteSpace(cwd))
        {
            return "(none)";
        }

        var name = Path.GetFileName(cwd.TrimEnd('\\', '/'));
        return string.IsNullOrEmpty(name) ? cwd : name;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n) && n > 0 ? n : 0;
}
