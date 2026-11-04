namespace Islet.Core.Notifications;

/// <summary>M7 notification settings (ACT-11 to 16).</summary>
public sealed record NotificationSettings
{
    public const int MaxTemplates = 20;

    /// <summary>ACT-11: saved <c>isletctl notify --template</c> defaults.</summary>
    public IReadOnlyList<NotifyTemplate> Templates { get; set; } = [];

    public NotifyTemplate? Template(string? name) =>
        name is null ? null : (Templates ?? []).FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    public NotificationSettings Normalized() => this with
    {
        Templates = [.. (Templates ?? []).Where(t => t is not null && !string.IsNullOrWhiteSpace(t.Name)).DistinctBy(t => t.Name.Trim(), StringComparer.OrdinalIgnoreCase).Take(MaxTemplates)],
    };

    // Records compare lists by reference; settings change detection needs the values.
    public bool Equals(NotificationSettings? other) => other is not null && (Templates ?? []).SequenceEqual(other.Templates ?? []);

    public override int GetHashCode() => (Templates ?? []).Count;
}
