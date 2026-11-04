namespace Islet.Core.Notifications;

/// <summary>M7 notification settings (ACT-11 to 16).</summary>
public sealed record NotificationSettings
{
    public const int MaxTemplates = 20;
    public const int MaxKeywords = 50;

    /// <summary>ACT-11: saved <c>isletctl notify --template</c> defaults.</summary>
    public IReadOnlyList<NotifyTemplate> Templates { get; set; } = [];

    /// <summary>ACT-12/15/16: per-source rules; a source without one keeps its defaults.</summary>
    public IReadOnlyList<SourceRule> Sources { get; set; } = [];

    /// <summary>ACT-12: banners whose title or subtitle holds one of these are not shown.</summary>
    public IReadOnlyList<string> MutedKeywords { get; set; } = [];

    /// <summary>ACT-12: the daily quiet window.</summary>
    public QuietHours QuietHours { get; set; } = new();

    /// <summary>ISL-16 / CUS-10: what the collapsed island says when nothing else is on.</summary>
    public IdleMessageSettings IdleMessage { get; set; } = new();

    public NotifyTemplate? Template(string? name) =>
        name is null ? null : (Templates ?? []).FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The owner's rule for a source, or the defaults (on, its own priority and sound, 80% volume).</summary>
    public SourceRule Rule(string source) =>
        (Sources ?? []).FirstOrDefault(r => string.Equals(r.Source, source, StringComparison.Ordinal)) ?? new SourceRule { Source = source };

    public NotificationSettings Normalized() => this with
    {
        Templates = [.. (Templates ?? []).Where(t => t is not null && !string.IsNullOrWhiteSpace(t.Name)).DistinctBy(t => t.Name.Trim(), StringComparer.OrdinalIgnoreCase).Take(MaxTemplates)],
        Sources = [.. (Sources ?? []).Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Source)).DistinctBy(r => r.Source).Select(r => r with { Volume = Math.Clamp(r.Volume, 0, 100) })],
        MutedKeywords = [.. (MutedKeywords ?? []).Select(k => k?.Trim() ?? string.Empty).Where(k => k.Length >= 2).Distinct(StringComparer.CurrentCultureIgnoreCase).Take(MaxKeywords)],
        QuietHours = QuietHours ?? new QuietHours(),
        IdleMessage = IdleMessage ?? new IdleMessageSettings(),
    };

    // Records compare lists by reference; settings change detection needs the values.
    public bool Equals(NotificationSettings? other) =>
        other is not null
        && (Templates ?? []).SequenceEqual(other.Templates ?? [])
        && (Sources ?? []).SequenceEqual(other.Sources ?? [])
        && (MutedKeywords ?? []).SequenceEqual(other.MutedKeywords ?? [])
        && Equals(QuietHours, other.QuietHours)
        && Equals(IdleMessage, other.IdleMessage);

    public override int GetHashCode() => HashCode.Combine((Templates ?? []).Count, (Sources ?? []).Count, (MutedKeywords ?? []).Count, QuietHours);
}
