using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islet.Core.Agents;

/// <summary>One Claude rate-limit window: how much of it is used (0–100) and when it resets.</summary>
public sealed record UsageWindow(double UsedPercent, DateTimeOffset? ResetsAt);

/// <summary>
/// Claude Code's usage as its status line reports it (code.claude.com/docs/en/statusline):
/// the 5-hour and 7-day limits (claude.ai Pro, Max and Ultra plans only) and the context window.
/// Numbers only: isletctl reads the status line JSON and sends just this, so folders, transcript
/// paths and session ids never reach Islet.
/// </summary>
public sealed record ClaudeUsage(
    UsageWindow? FiveHour,
    UsageWindow? SevenDay,
    long? ContextTokens,
    long? ContextSize,
    double? ContextPercent,
    string? Model,
    DateTimeOffset At)
{
    public const string Kind = "usage";

    /// <summary>The window the island's ring shows: the 5-hour limit, else the weekly one.</summary>
    [JsonIgnore]
    public UsageWindow? Ring => FiveHour ?? SevenDay;

    /// <summary>Reads a status line payload; null when it carries nothing worth showing.</summary>
    public static ClaudeUsage? FromStatusLine(string json, DateTimeOffset at)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var limits = Child(root, "rate_limits");
            var context = Child(root, "context_window");
            var usage = new ClaudeUsage(
                Window(limits, "five_hour"),
                Window(limits, "seven_day"),
                Long(context, "total_input_tokens"),
                Long(context, "context_window_size"),
                Number(context, "used_percentage"),
                Child(root, "model") is { } model && model.TryGetProperty("display_name", out var name) && name.ValueKind == JsonValueKind.String ? Short(name.GetString()) : null,
                at);
            return usage.FiveHour is null && usage.SevenDay is null && usage.ContextTokens is null ? null : usage;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the account usage Claude's own Account &amp; Usage panel shows (the owner's sign-in;
    /// <c>five_hour</c> and <c>seven_day</c> with <c>utilization</c> and an ISO <c>resets_at</c>).
    /// Null when neither limit is there.
    /// </summary>
    public static ClaudeUsage? FromAccountUsage(string json, DateTimeOffset at)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var five = AccountWindow(root, "five_hour");
            var week = AccountWindow(root, "seven_day");
            return five is null && week is null ? null : new ClaudeUsage(five, week, null, null, null, null, at);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static UsageWindow? AccountWindow(JsonElement root, string name)
    {
        if (Child(root, name) is not { } w || Number(w, "utilization") is not { } used)
        {
            return null;
        }

        DateTimeOffset? resets = w.TryGetProperty("resets_at", out var r) && r.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(r.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed) ? parsed : null;
        return new UsageWindow(Math.Clamp(used, 0, 100), resets);
    }

    /// <summary>The same usage with windows whose reset time has passed dropped (as Claude Code does).</summary>
    public ClaudeUsage Current(DateTimeOffset now) => this with
    {
        FiveHour = FiveHour is { ResetsAt: { } r } && r <= now ? null : FiveHour,
        SevenDay = SevenDay is { ResetsAt: { } s } && s <= now ? null : SevenDay,
    };

    /// <summary>
    /// The island ring: the 5-hour limit's percentage (else the weekly one) and a tooltip with every
    /// number known; (null, null) hides the ring (no report yet, or a plan without limits).
    /// </summary>
    public static (double? Used, string? Tooltip) Summary(ClaudeUsage? usage, DateTimeOffset now)
    {
        if (usage?.Current(now) is not { Ring: { } ring } current)
        {
            return (null, null);
        }

        var lines = new List<string>();
        if (current.FiveHour is { } five)
        {
            lines.Add($"5-hour limit: {Describe(five, now)}");
        }

        if (current.SevenDay is { } week)
        {
            lines.Add($"Weekly limit: {Describe(week, now)}");
        }

        if (current.ContextTokens is { } tokens)
        {
            lines.Add(current.ContextSize is { } size and > 0 ? $"Context: {Tokens(tokens)} of {Tokens(size)} tokens" : $"Context: {Tokens(tokens)} tokens");
        }

        return (ring.UsedPercent, string.Join(Environment.NewLine, lines));
    }

    /// <summary>"38% used · resets in 2h 14m".</summary>
    public static string Describe(UsageWindow window, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(window);
        var used = string.Create(CultureInfo.InvariantCulture, $"{Math.Round(window.UsedPercent):0}% used");
        return window.ResetsAt is { } at && at > now ? $"{used} · resets in {Until(at - now)}" : used;
    }

    /// <summary>"2h 14m", "3d 4h", "12m".</summary>
    public static string Until(TimeSpan left) => left.TotalDays >= 1
        ? $"{(int)left.TotalDays}d {left.Hours}h"
        : left.TotalHours >= 1 ? $"{(int)left.TotalHours}h {left.Minutes}m" : $"{Math.Max(1, (int)Math.Ceiling(left.TotalMinutes))}m";

    /// <summary>"15.5k", "1.2M".</summary>
    public static string Tokens(long tokens) => tokens >= 1_000_000
        ? string.Create(CultureInfo.InvariantCulture, $"{tokens / 1_000_000.0:0.#}M")
        : tokens >= 1_000 ? string.Create(CultureInfo.InvariantCulture, $"{tokens / 1_000.0:0.#}k") : tokens.ToString(CultureInfo.InvariantCulture);

    private static JsonElement? Child(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var child) && child.ValueKind == JsonValueKind.Object ? child : null;

    private static UsageWindow? Window(JsonElement? limits, string name)
    {
        if (limits is not { } l || Child(l, name) is not { } w || Number(w, "used_percentage") is not { } used)
        {
            return null;
        }

        DateTimeOffset? resets = Long(w, "resets_at") is { } epoch and > 0 ? DateTimeOffset.FromUnixTimeSeconds(epoch) : null;
        return new UsageWindow(Math.Clamp(used, 0, 100), resets);
    }

    private static double? Number(JsonElement? e, string name) =>
        e is { } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static long? Long(JsonElement? e, string name) =>
        Number(e, name) is { } d ? (long)d : null;

    private static string? Short(string? text) => text is null ? null : text.Length <= 40 ? text : text[..40];
}

[JsonSerializable(typeof(ClaudeUsage))]
public sealed partial class ClaudeUsageJsonContext : JsonSerializerContext;
