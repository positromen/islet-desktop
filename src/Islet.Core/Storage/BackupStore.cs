using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace Islet.Core.Storage;

/// <summary>One backup: when it was taken, why ("daily", "manual", "before restore") and its size on disk.</summary>
public sealed record BackupInfo(string Folder, DateTimeOffset Taken, string Reason, long Bytes)
{
    public string SettingsFile => Path.Combine(Folder, "settings.json");

    public string DatabaseFile => Path.Combine(Folder, "islet.db");
}

/// <summary>
/// PLT-14/15: snapshots of settings.json and the database (SQLite's online backup, safe while Islet
/// runs) under backups\snapshots, newest <see cref="Keep"/> kept. Secrets live in Credential Manager
/// and never in a backup; clipboard history stays encrypted inside the database copy.
/// </summary>
public sealed class BackupStore(IsletPaths paths, IIsletDatabase database, TimeProvider time)
{
    public const int Keep = 7;

    private const string Stamp = "yyyyMMdd-HHmmss";

    private string Root => Path.Combine(paths.Backups, "snapshots");

    public BackupInfo Create(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var taken = time.GetUtcNow();
        var name = $"{taken.UtcDateTime.ToString(Stamp, CultureInfo.InvariantCulture)}-{Slug(reason)}";
        var folder = Path.Combine(Root, name);
        for (var n = 2; Directory.Exists(folder); n++)
        {
            folder = Path.Combine(Root, $"{name}-{n}");
        }

        Directory.CreateDirectory(folder);
        if (File.Exists(paths.SettingsFile))
        {
            File.Copy(paths.SettingsFile, Path.Combine(folder, "settings.json"));
        }

        using (var live = database.Open())
        using (var copy = new SqliteConnection($"Data Source={Path.Combine(folder, "islet.db")};Pooling=False"))
        {
            copy.Open();
            live.BackupDatabase(copy);
        }

        Prune();
        return Describe(folder) ?? throw new IOException("The backup wasn't written.");
    }

    /// <summary>Newest first.</summary>
    public List<BackupInfo> List()
    {
        if (!Directory.Exists(Root))
        {
            return [];
        }

        return [.. Directory.GetDirectories(Root).Select(Describe).OfType<BackupInfo>().OrderByDescending(b => b.Taken)];
    }

    /// <summary>Whether a backup was taken on the local day of now (for the daily one).</summary>
    public bool HasOneFromToday(TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var today = TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).Date;
        return List().Any(b => TimeZoneInfo.ConvertTime(b.Taken, zone).Date == today);
    }

    /// <summary>Copies the backup's database over the live one (SQLite's online backup, so open connections see it).</summary>
    public void RestoreDatabase(BackupInfo backup)
    {
        ArgumentNullException.ThrowIfNull(backup);
        if (!File.Exists(backup.DatabaseFile))
        {
            throw new FileNotFoundException("This backup has no database.", backup.DatabaseFile);
        }

        using var source = new SqliteConnection($"Data Source={backup.DatabaseFile};Mode=ReadOnly;Pooling=False");
        source.Open();
        using var live = database.Open();
        source.BackupDatabase(live);
    }

    /// <summary>
    /// Restore happens at the next start, before anything opens the settings or the database, so no
    /// running service can write its old state over the restored data. A "before restore" backup is
    /// taken first, so a restore can itself be undone.
    /// </summary>
    public void RequestRestore(BackupInfo backup)
    {
        ArgumentNullException.ThrowIfNull(backup);
        if (!Inside(paths, backup.Folder) || !File.Exists(backup.DatabaseFile))
        {
            throw new FileNotFoundException("This backup is incomplete.", backup.DatabaseFile);
        }

        Create("before restore");
        File.WriteAllText(PendingFile(paths), Path.GetFileName(backup.Folder));
    }

    public bool RestorePending => File.Exists(PendingFile(paths));

    public void CancelRestore() => File.Delete(PendingFile(paths));

    /// <summary>Call at start, before the settings load and before the database opens. Returns what was restored.</summary>
    public static BackupInfo? ApplyPendingRestore(IsletPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var marker = PendingFile(paths);
        if (!File.Exists(marker))
        {
            return null;
        }

        var name = Path.GetFileName(File.ReadAllText(marker).Trim());
        File.Delete(marker);
        var folder = Path.Combine(paths.Backups, "snapshots", name);
        if (name.Length == 0 || Describe(folder) is not { } backup || !File.Exists(backup.DatabaseFile))
        {
            return null;
        }

        if (File.Exists(backup.SettingsFile))
        {
            File.Copy(backup.SettingsFile, paths.SettingsFile, overwrite: true);
        }

        using (var source = new SqliteConnection($"Data Source={backup.DatabaseFile};Mode=ReadOnly;Pooling=False"))
        using (var live = new SqliteConnection($"Data Source={paths.Database};Pooling=False"))
        {
            source.Open();
            live.Open();
            source.BackupDatabase(live);
        }

        return backup;
    }

    /// <summary>The top-level settings sections (General, Island, ...) that differ between this backup and now.</summary>
    public List<string> SettingsDifferences(BackupInfo backup)
    {
        ArgumentNullException.ThrowIfNull(backup);
        var then = ReadObject(backup.SettingsFile);
        var now = ReadObject(paths.SettingsFile);
        return [.. then.Select(p => p.Key).Union(now.Select(p => p.Key), StringComparer.Ordinal)
            .Where(k => k != "schemaVersion" && !JsonNode.DeepEquals(then[k], now[k]))
            .Order(StringComparer.Ordinal)];
    }

    public void Delete(BackupInfo backup)
    {
        ArgumentNullException.ThrowIfNull(backup);
        if (Inside(paths, backup.Folder) && Directory.Exists(backup.Folder))
        {
            Directory.Delete(backup.Folder, recursive: true);
        }
    }

    private static string PendingFile(IsletPaths paths) => Path.Combine(paths.Backups, "restore-pending");

    private static bool Inside(IsletPaths paths, string folder) =>
        Path.GetFullPath(folder).StartsWith(Path.GetFullPath(Path.Combine(paths.Backups, "snapshots")) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static JsonObject ReadObject(string file)
    {
        try
        {
            return File.Exists(file) && JsonNode.Parse(File.ReadAllText(file)) is JsonObject o ? o : [];
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    private void Prune()
    {
        foreach (var old in List().Skip(Keep))
        {
            Delete(old);
        }
    }

    private static BackupInfo? Describe(string folder)
    {
        var name = Path.GetFileName(folder);
        if (name.Length < Stamp.Length || !DateTime.TryParseExact(name[..Stamp.Length], Stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var taken))
        {
            return null;
        }

        var reason = name.Length > Stamp.Length + 1 ? name[(Stamp.Length + 1)..].Replace('-', ' ') : "backup";
        var bytes = Directory.EnumerateFiles(folder).Sum(f => new FileInfo(f).Length);
        return new BackupInfo(folder, new DateTimeOffset(taken, TimeSpan.Zero), reason, bytes);
    }

    private static string Slug(string reason) =>
        new([.. reason.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')]);
}
