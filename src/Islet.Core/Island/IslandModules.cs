namespace Islet.Core.Island;

/// <summary>
/// One island mode (SPEC §3.3). Views are created by the App; Core only sees them as objects.
/// <see cref="Deactivate"/> must stop the module's producers.
/// </summary>
public interface IIslandModule
{
    string Id { get; }

    string Title { get; }

    /// <summary>Segoe Fluent Icons glyph.</summary>
    string Glyph { get; }

    int Order { get; }

    /// <summary>Expanded height in DIP (160–340).</summary>
    double ExpandedHeight { get; }

    /// <summary>The one-line summary shown in peek, e.g. "Nothing playing".</summary>
    string PeekSummary { get; }

    /// <summary>Creates the expanded view (a WPF element in the App).</summary>
    object CreateExpandedView();

    void Activate();

    void Deactivate();
}

/// <summary>How to build a module, so disabled ones are never created (CUS-09).</summary>
public sealed record IslandModuleRegistration(string Id, int Order, Func<IIslandModule> Create);

/// <summary>The enabled modules in order, the current one, and switching with wrap-around (ISL-02).</summary>
public sealed class IslandModuleSet : IDisposable
{
    private readonly List<IIslandModule> _modules;
    private int _index;

    public IslandModuleSet(IEnumerable<IslandModuleRegistration> registrations, IEnumerable<string> disabled, string? lastMode, IReadOnlyList<string>? order = null)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        var off = new HashSet<string>(disabled ?? [], StringComparer.OrdinalIgnoreCase);
        _modules = [.. registrations
            .Where(r => !off.Contains(r.Id))
            .OrderBy(r => IslandTabs.Rank(order, r.Id, r.Order))
            .ThenBy(r => r.Order)
            .Select(r => r.Create())];
        _index = Math.Max(0, _modules.FindIndex(m => string.Equals(m.Id, lastMode, StringComparison.OrdinalIgnoreCase)));
        Current?.Activate();
    }

    /// <summary>Raised after the current module changes; the argument is +1 (next) or -1 (previous).</summary>
    public event EventHandler<int>? Switched;

    public IReadOnlyList<IIslandModule> Modules => _modules;

    public IIslandModule? Current => _modules.Count == 0 ? null : _modules[_index];

    public void Next() => Move(+1);

    public void Previous() => Move(-1);

    public void Select(string id)
    {
        var index = _modules.FindIndex(m => m.Id == id);
        if (index >= 0 && index != _index)
        {
            SwitchTo(index, index > _index ? +1 : -1);
        }
    }

    public void Dispose()
    {
        Current?.Deactivate();
        foreach (var module in _modules.OfType<IDisposable>())
        {
            module.Dispose();
        }

        _modules.Clear();
    }

    private void Move(int direction)
    {
        if (_modules.Count > 1)
        {
            SwitchTo((_index + direction + _modules.Count) % _modules.Count, direction);
        }
    }

    private void SwitchTo(int index, int direction)
    {
        Current?.Deactivate();
        _index = index;
        Current?.Activate();
        Switched?.Invoke(this, direction);
    }
}
