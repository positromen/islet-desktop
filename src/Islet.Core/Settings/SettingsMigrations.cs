using System.Text.Json.Nodes;

namespace Islet.Core.Settings;

/// <summary>Moves a settings document from <see cref="FromVersion"/> to FromVersion + 1.</summary>
public interface ISettingsMigration
{
    int FromVersion { get; }

    void Apply(JsonObject root);
}

public sealed class SettingsMigrationException(string message) : Exception(message);

public static class SettingsMigrator
{
    public const string VersionKey = "schemaVersion";

    /// <summary>The migrations that ship with this build, oldest first.</summary>
    public static IReadOnlyList<ISettingsMigration> BuiltIn { get; } = [new V0ToV1()];

    /// <summary>Applies migrations one version at a time until <paramref name="targetVersion"/>.</summary>
    public static void Migrate(JsonObject root, int targetVersion, IReadOnlyList<ISettingsMigration> migrations)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(migrations);

        var version = ReadVersion(root);
        while (version < targetVersion)
        {
            var step = migrations.FirstOrDefault(m => m.FromVersion == version)
                ?? throw new SettingsMigrationException($"No settings migration from version {version}.");
            step.Apply(root);
            version++;
            root[VersionKey] = version;
        }
    }

    /// <summary>A file without schemaVersion is version 0.</summary>
    public static int ReadVersion(JsonObject root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var node = root[VersionKey];
        if (node is null)
        {
            return 0;
        }

        return node is JsonValue value && value.TryGetValue<int>(out var version) && version >= 0
            ? version
            : throw new SettingsMigrationException("schemaVersion is not a whole number.");
    }

    /// <summary>
    /// Version 0 = a file written before schemaVersion existed (pre-release builds or by hand).
    /// It kept startup keys at the top level; version 1 groups them under "general".
    /// </summary>
    private sealed class V0ToV1 : ISettingsMigration
    {
        public int FromVersion => 0;

        public void Apply(JsonObject root)
        {
            var general = root["general"] as JsonObject ?? [];
            Move(root, general, "startWithWindows");
            Move(root, general, "startDelaySeconds");
            root["general"] = general;
        }

        private static void Move(JsonObject from, JsonObject to, string key)
        {
            if (from.Remove(key, out var value) && !to.ContainsKey(key))
            {
                to[key] = value;
            }
        }
    }
}
