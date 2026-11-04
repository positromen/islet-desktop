using System.Globalization;
using Islet.Core.Storage;

namespace Islet.Core.Clipboard;

/// <summary>One history item: what was copied, when, and whether the owner pinned it.</summary>
public sealed record ClipboardEntry(long Id, DateTimeOffset At, bool Pinned, ClipboardContent Content)
{
    public ClipboardKind Kind => Content.Kind;
}

/// <summary>
/// TLS-01: the history in SQLite (migration 8). Every payload is sealed by <see cref="ClipboardCrypto"/>;
/// the table holds only the kind, the times, the pin, a keyed digest and ciphertext.
/// </summary>
public sealed class ClipboardStore(IIsletDatabase database, ClipboardCrypto crypto)
{
    public static StorageMigration Migration { get; } = new(8, "clipboard", """
        CREATE TABLE clipboard_items (
            id          INTEGER PRIMARY KEY AUTOINCREMENT,
            kind        INTEGER NOT NULL,
            created_utc TEXT NOT NULL,
            pinned      INTEGER NOT NULL DEFAULT 0,
            digest      BLOB NOT NULL UNIQUE,
            payload     BLOB NOT NULL
        );
        CREATE INDEX clipboard_items_created ON clipboard_items (created_utc);
        """);

    /// <summary>The newest <paramref name="max"/> items that still decrypt, newest first.</summary>
    public List<ClipboardEntry> Load(int max)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, created_utc, pinned, payload FROM clipboard_items ORDER BY pinned DESC, created_utc DESC LIMIT $max";
        command.Parameters.AddWithValue("$max", max);
        using var reader = command.ExecuteReader();
        var items = new List<ClipboardEntry>();
        while (reader.Read())
        {
            // An item that no longer decrypts (key replaced) is simply not shown.
            if (crypto.Open((byte[])reader["payload"]) is { } plain && ClipboardContent.FromBytes(plain) is { } content)
            {
                items.Add(new ClipboardEntry(reader.GetInt64(0), Parse(reader.GetString(1)), reader.GetInt64(2) != 0, content));
            }
        }

        return items;
    }

    /// <summary>
    /// Saves a copy. The same content copied again moves to the top instead of being stored twice;
    /// the returned entry keeps its id and pin.
    /// </summary>
    public ClipboardEntry Add(ClipboardContent content, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(content);
        var plain = content.ToBytes();
        var digest = crypto.Digest(plain);
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO clipboard_items (kind, created_utc, digest, payload) VALUES ($k, $t, $d, $p)
            ON CONFLICT (digest) DO UPDATE SET created_utc = $t
            RETURNING id, pinned;
            """;
        command.Parameters.AddWithValue("$k", (int)content.Kind);
        command.Parameters.AddWithValue("$t", Format(at));
        command.Parameters.AddWithValue("$d", digest);
        command.Parameters.AddWithValue("$p", crypto.Seal(plain));
        using var reader = command.ExecuteReader();
        reader.Read();
        return new ClipboardEntry(reader.GetInt64(0), at, reader.GetInt64(1) != 0, content);
    }

    public void SetPinned(long id, bool pinned) => Execute("UPDATE clipboard_items SET pinned = $v WHERE id = $id", ("$id", id), ("$v", pinned ? 1 : 0));

    public void Delete(long id) => Execute("DELETE FROM clipboard_items WHERE id = $id", ("$id", id));

    /// <summary>"Clear all": pinned items stay unless <paramref name="includePinned"/>.</summary>
    public void Clear(bool includePinned = false) => Execute(includePinned ? "DELETE FROM clipboard_items" : "DELETE FROM clipboard_items WHERE pinned = 0");

    /// <summary>Retention: unpinned items beyond <paramref name="maxItems"/> or older than <paramref name="maxAge"/> go. Returns how many.</summary>
    public int Trim(int maxItems, TimeSpan maxAge, DateTimeOffset now)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM clipboard_items WHERE pinned = 0 AND (created_utc < $cutoff OR id NOT IN (
                SELECT id FROM clipboard_items WHERE pinned = 0 ORDER BY created_utc DESC LIMIT $max));
            """;
        command.Parameters.AddWithValue("$cutoff", Format(now - maxAge));
        command.Parameters.AddWithValue("$max", maxItems);
        return command.ExecuteNonQuery();
    }

    private void Execute(string sql, params (string Name, object Value)[] parameters)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        command.ExecuteNonQuery();
    }

    private static string Format(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
