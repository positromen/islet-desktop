namespace Islet.Core;

/// <summary>Every file Islet writes lives under one root (SPEC §3.7).</summary>
public sealed class IsletPaths(string root)
{
    public static IsletPaths ForCurrentUser() =>
        new(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Branding.DataFolderName));

    public string Root { get; } = root;

    public string SettingsFile => Path.Combine(Root, "settings.json");

    public string Database => Path.Combine(Root, "islet.db");

    public string Logs => Path.Combine(Root, "logs");

    public string Crash => Path.Combine(Root, "crash");

    public string Cache => Path.Combine(Root, "cache");

    public string Backups => Path.Combine(Root, "backups");

    public string Plugins => Path.Combine(Root, "plugins");

    public string Models => Path.Combine(Root, "models");

    public string Bin => Path.Combine(Root, "bin");

    /// <summary>AGT-18: where Islet connected agent hooks (read by isletctl agents disconnect).</summary>
    public string AgentConnections => Path.Combine(Root, "agent-connections.json");

    public void EnsureCreated()
    {
        foreach (var dir in new[] { Root, Logs, Crash, Cache, Backups })
        {
            Directory.CreateDirectory(dir);
        }
    }
}
