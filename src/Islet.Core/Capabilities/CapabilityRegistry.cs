using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Islet.Core.Capabilities;

public interface ICapabilityRegistry
{
    IReadOnlyList<Capability> All { get; }

    Capability? Get(string id);

    bool IsAvailable(string id);

    void Set(Capability capability);

    /// <summary>
    /// Runs every probe on the thread pool; a probe that throws is recorded as unavailable with the reason.
    /// <see cref="Changed"/> may fire on any thread.
    /// </summary>
    Task ProbeAllAsync(IEnumerable<ICapabilityProbe> probes, CancellationToken cancellationToken);

    event EventHandler<CapabilityChangedEventArgs>? Changed;
}

public sealed class CapabilityChangedEventArgs(Capability capability) : EventArgs
{
    public Capability Capability { get; } = capability;
}

public sealed class CapabilityRegistry(ILogger<CapabilityRegistry> logger) : ICapabilityRegistry
{
    private readonly ConcurrentDictionary<string, Capability> _items = new(StringComparer.Ordinal);

    public event EventHandler<CapabilityChangedEventArgs>? Changed;

    public IReadOnlyList<Capability> All =>
        [.. _items.Values.OrderBy(c => c.Name, StringComparer.CurrentCulture)];

    public Capability? Get(string id) => _items.GetValueOrDefault(id);

    public bool IsAvailable(string id) => Get(id)?.IsAvailable ?? false;

    public void Set(Capability capability)
    {
        ArgumentNullException.ThrowIfNull(capability);
        var previous = _items.GetValueOrDefault(capability.Id);
        _items[capability.Id] = capability;
        if (previous != capability)
        {
            Changed?.Invoke(this, new CapabilityChangedEventArgs(capability));
        }
    }

    public async Task ProbeAllAsync(IEnumerable<ICapabilityProbe> probes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(probes);
        var list = probes.ToList();
        foreach (var probe in list)
        {
            Set(new Capability(probe.Id, probe.Name, CapabilityState.Unknown, "Checking"));
        }

        // Thread pool: a slow probe never blocks the caller (the UI thread at startup).
        await Task.WhenAll(list.Select(p => Task.Run(() => ProbeOneAsync(p, cancellationToken), cancellationToken)));
    }

    private async Task ProbeOneAsync(ICapabilityProbe probe, CancellationToken cancellationToken)
    {
        try
        {
            var result = await probe.ProbeAsync(cancellationToken);
            Set(result);
            logger.LogInformation("Capability {Id}: {State} {Reason}", result.Id, result.State, result.Reason);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Capability probe {Id} failed", probe.Id);
            Set(new Capability(probe.Id, probe.Name, CapabilityState.Unavailable, $"The check failed: {ex.Message}"));
        }
    }
}
