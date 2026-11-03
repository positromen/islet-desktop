namespace Islet.Core.Controls;

/// <summary>One Core Audio session on the speakers (CTL-17).</summary>
public sealed record AudioSessionInfo(int ProcessId, string Name, string? ExePath, float Volume, bool Muted, bool Playing, bool IsSystemSounds);

/// <summary>An app in the mixer: all its sessions together (browsers play from several helper processes).</summary>
public sealed record MixerApp(string Name, IReadOnlyList<int> ProcessIds, string? ExePath, float Volume, bool Muted, bool Playing)
{
    public int Percent => (int)Math.Round(Volume * 100);
}

public static class Mixer
{
    public const string SystemSoundsName = "System sounds";

    /// <summary>
    /// Groups sessions by app name. The app's level is its loudest session's; it counts as muted
    /// only when every session is. Playing apps come first, then by name; system sounds last.
    /// </summary>
    public static IReadOnlyList<MixerApp> Group(IEnumerable<AudioSessionInfo> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return [.. sessions
            .GroupBy(s => s.IsSystemSounds ? SystemSoundsName : s.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new MixerApp(
                g.First().IsSystemSounds ? SystemSoundsName : g.First().Name,
                [.. g.Select(s => s.ProcessId).Distinct()],
                g.Select(s => s.ExePath).FirstOrDefault(p => p is not null),
                g.Max(s => s.Volume),
                g.All(s => s.Muted),
                g.Any(s => s.Playing)))
            .OrderBy(a => a.Name == SystemSoundsName)
            .ThenByDescending(a => a.Playing)
            .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>A readable app name: the exe's description ("Firefox"), else its file name without ".exe".</summary>
    public static string NameFor(string? displayName, string? fileDescription, string? processName)
    {
        // Session display names like "@%SystemRoot%\System32\AudioSrv.Dll,-202" are resource references, not names.
        if (!string.IsNullOrWhiteSpace(displayName) && !displayName.StartsWith('@'))
        {
            return displayName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(fileDescription))
        {
            return fileDescription.Trim();
        }

        return string.IsNullOrWhiteSpace(processName) ? "Unknown app" : processName.Trim();
    }
}
