namespace Islet.Core.Capabilities;

public enum CapabilityState
{
    Unknown,
    Available,
    Partial,
    Unavailable,
}

/// <summary>How the owner can make an unavailable capability work, e.g. an ms-settings: link.</summary>
public sealed record CapabilityFix(string Label, string Target);

/// <summary>One row of the capability matrix shown on the diagnostics page.</summary>
public sealed record Capability(
    string Id,
    string Name,
    CapabilityState State,
    string? Reason = null,
    CapabilityFix? Fix = null)
{
    public bool IsAvailable => State is CapabilityState.Available or CapabilityState.Partial;
}

/// <summary>Checks one capability. Implementations live in Islet.Platform.</summary>
public interface ICapabilityProbe
{
    string Id { get; }

    string Name { get; }

    Task<Capability> ProbeAsync(CancellationToken cancellationToken);
}
