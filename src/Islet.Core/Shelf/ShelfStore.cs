using System.Globalization;
using Islet.Core.Storage;

namespace Islet.Core.Shelf;

/// <summary>A file or folder on the shelf: a reference to where it is, never a copy.</summary>
public sealed record ShelfItem(long Id, string Path, DateTimeOffset Added)
{
    public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : Path;
}

/// <summary>
/// TLS-22: the shelf in SQLite (migration 10). Newest first; dropping a path that's already there
/// moves it to the front. Capped at <see cref="MaxItems"/>; the oldest fall off.
/// </summary>
public sealed class ShelfStore(IIsletDatabase database)
{
    public const int MaxItems = 60;

    public static StorageMigration Migration { get; } = new(10, "shelf", """
        CREATE TABLE shelf_items (
            id        INTEGER PRIMARY KEY AUTOINCREMENT,
            path      TEXT NOT NULL UNIQUE COLLATE NOCASE,
            added_utc TEXT NOT NULL
        );
        """);

    public List<ShelfItem> Load()
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, path, added_utc FROM shelf_items ORDER BY added_utc DESC, id DESC";
        using var reader = command.ExecuteReader();
        var items = new List<ShelfItem>();
        while (reader.Read())
        {
            items.Add(new ShelfItem(reader.GetInt64(0), reader.GetString(1), DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)));
        }

        return items;
    }

    /// <summary>Adds paths (blank ones are skipped); returns how many were added or moved to the front.</summary>
    public int Add(IEnumerable<string> paths, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(paths);
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var count = 0;
        var tick = 0;
        foreach (var path in paths.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO shelf_items (path, added_utc) VALUES ($path, $t)
                ON CONFLICT (path) DO UPDATE SET added_utc = $t
                """;
            command.Parameters.AddWithValue("$path", path);

            // A drop of several files keeps their order: each one a tick later than the one before.
            command.Parameters.AddWithValue("$t", Format(at.AddTicks(tick++)));
            count += command.ExecuteNonQuery();
        }

        using (var trim = connection.CreateCommand())
        {
            trim.Transaction = transaction;
            trim.CommandText = "DELETE FROM shelf_items WHERE id NOT IN (SELECT id FROM shelf_items ORDER BY added_utc DESC, id DESC LIMIT $max)";
            trim.Parameters.AddWithValue("$max", MaxItems);
            trim.ExecuteNonQuery();
        }

        transaction.Commit();
        return count;
    }

    public void Remove(long id)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM shelf_items WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public void Clear()
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM shelf_items";
        command.ExecuteNonQuery();
    }

    private static string Format(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
}
