using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace Islet.Core.Settings;

public interface ISettingsService
{
    IsletSettings Current { get; }

    /// <summary>Set when loading had to fall back to defaults; shown to the owner once.</summary>
    string? LoadWarning { get; }

    void Load();

    /// <summary>Applies a change, saves atomically and raises <see cref="Changed"/>. A no-op change does nothing.</summary>
    void Update(Func<IsletSettings, IsletSettings> change);

    event EventHandler<SettingsChangedEventArgs>? Changed;
}

public sealed class SettingsChangedEventArgs(IsletSettings previous, IsletSettings current) : EventArgs
{
    public IsletSettings Previous { get; } = previous;

    public IsletSettings Current { get; } = current;
}

public sealed class SettingsService(
    IsletPaths paths,
    ILogger<SettingsService> logger,
    TimeProvider? time = null,
    IReadOnlyList<ISettingsMigration>? migrations = null) : ISettingsService
{
    private readonly Lock _gate = new();
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly IReadOnlyList<ISettingsMigration> _migrations = migrations ?? SettingsMigrator.BuiltIn;

    public event EventHandler<SettingsChangedEventArgs>? Changed;

    public IsletSettings Current { get; private set; } = new();

    public string? LoadWarning { get; private set; }

    public void Load()
    {
        lock (_gate)
        {
            LoadWarning = null;
            var file = paths.SettingsFile;
            if (!File.Exists(file))
            {
                Current = new IsletSettings();
                Save(Current);
                logger.LogInformation("No settings file; defaults written");
                return;
            }

            try
            {
                Current = Read(file);
            }
            catch (Exception ex) when (ex is JsonException or SettingsMigrationException or InvalidDataException)
            {
                var backup = Backup(file, "corrupt");
                logger.LogWarning(ex, "Settings file unreadable; backed up to {Backup}, defaults loaded", backup);
                LoadWarning = $"Your settings file couldn't be read, so defaults are loaded. The old file is saved as {Path.GetFileName(backup)} in the backups folder.";
                Current = new IsletSettings();
                Save(Current);
            }
        }
    }

    public void Update(Func<IsletSettings, IsletSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        IsletSettings previous;
        IsletSettings next;
        lock (_gate)
        {
            previous = Current;
            next = change(previous).Normalized();
            if (next == previous)
            {
                return;
            }

            Save(next);
            Current = next;
        }

        Changed?.Invoke(this, new SettingsChangedEventArgs(previous, next));
    }

    private IsletSettings Read(string file)
    {
        var text = File.ReadAllText(file);
        var options = new JsonNodeOptions { PropertyNameCaseInsensitive = false };
        var documentOptions = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        if (JsonNode.Parse(text, options, documentOptions) is not JsonObject root)
        {
            throw new InvalidDataException("The settings file is not a JSON object.");
        }

        var version = SettingsMigrator.ReadVersion(root);
        if (version > IsletSettings.CurrentSchemaVersion)
        {
            throw new SettingsMigrationException(
                $"Settings version {version} is newer than this build supports ({IsletSettings.CurrentSchemaVersion}).");
        }

        var migrated = version < IsletSettings.CurrentSchemaVersion;
        if (migrated)
        {
            var backup = Backup(file, $"v{version}");
            SettingsMigrator.Migrate(root, IsletSettings.CurrentSchemaVersion, _migrations);
            logger.LogInformation("Settings migrated from version {From} to {To}; backup {Backup}", version, IsletSettings.CurrentSchemaVersion, backup);
        }

        var settings = root.Deserialize(SettingsJsonContext.Default.IsletSettings)
            ?? throw new InvalidDataException("The settings file is empty.");
        settings = settings.Normalized();
        if (migrated)
        {
            Save(settings);
        }

        return settings;
    }

    /// <summary>Writes to a temp file, flushes to disk, then replaces the real file in one move.</summary>
    private void Save(IsletSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(paths.SettingsFile)!);
        var temp = paths.SettingsFile + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            JsonSerializer.Serialize(stream, settings, SettingsJsonContext.Default.IsletSettings);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, paths.SettingsFile, overwrite: true);
    }

    private string Backup(string file, string reason)
    {
        Directory.CreateDirectory(paths.Backups);
        var stamp = _time.GetUtcNow().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        var target = Path.Combine(paths.Backups, $"settings.{reason}-{stamp}.json");
        File.Copy(file, target, overwrite: true);
        return target;
    }
}
