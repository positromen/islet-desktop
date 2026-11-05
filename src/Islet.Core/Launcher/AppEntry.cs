namespace Islet.Core.Launcher;

public enum AppKind
{
    /// <summary>A desktop program (a Start-menu shortcut or an exe).</summary>
    Desktop,

    /// <summary>A packaged (Store) app; the target is its AppUserModelID.</summary>
    Packaged,

    /// <summary>A Settings page; the target is an ms-settings: URI (TLS-25).</summary>
    Setting,
}

/// <summary>
/// TLS-23: something the launcher can open. <see cref="Target"/> is the Apps folder's parsing name
/// (a path or an AppUserModelID) or an ms-settings: URI. <see cref="Keywords"/> also match a query.
/// </summary>
public sealed record AppEntry(string Name, string Target, AppKind Kind, IReadOnlyList<string>? Keywords = null);

/// <summary>How often and how recently the owner opened a target from the launcher.</summary>
public sealed record LaunchStats(int Count, DateTimeOffset Last);

public sealed record RankedEntry(AppEntry Entry, double Score);
