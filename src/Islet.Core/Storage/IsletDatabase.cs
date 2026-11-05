using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Islet.Core.Storage;

/// <summary>One versioned schema step. Versions start at 1 and never change once shipped.</summary>
public sealed record StorageMigration(int Version, string Name, string Sql);

public interface IIsletDatabase
{
    /// <summary>Creates the file if needed, turns on WAL and applies pending migrations.</summary>
    void Initialize();

    /// <summary>Opens a new connection; dispose it when done (connections are pooled).</summary>
    SqliteConnection Open();

    int SchemaVersion { get; }
}

public sealed class IsletDatabase(
    IsletPaths paths,
    ILogger<IsletDatabase> logger,
    IReadOnlyList<StorageMigration>? migrations = null,
    bool pooling = true) : IIsletDatabase
{
    /// <summary>The schema that ships with this build. Each module appends its own steps.</summary>
    public static IReadOnlyList<StorageMigration> BuiltIn { get; } =
    [
        new(1, "app_meta", """
            CREATE TABLE app_meta (
                key   TEXT PRIMARY KEY NOT NULL,
                value TEXT NOT NULL
            );
            INSERT INTO app_meta (key, value) VALUES ('created_utc', strftime('%Y-%m-%dT%H:%M:%SZ', 'now'));
            """),
        Islet.Core.Music.Lyrics.LyricsService.Migration,
        Islet.Core.Agents.AgentHistory.Migration,
        Islet.Core.SystemStatus.SystemHistory.Migration,
        Islet.Core.Calendar.CalendarStore.Migration,
        Islet.Core.Timers.TimerStore.Migration,
        Islet.Core.History.ActivityHistory.Migration,
        Islet.Core.Clipboard.ClipboardStore.Migration,
        Islet.Core.Launcher.LaunchHistory.Migration,
        Islet.Core.Shelf.ShelfStore.Migration,
        Islet.Core.Agents.Usage.UsageStore.Migration,
    ];

    private readonly List<StorageMigration> _migrations = Validate(migrations ?? BuiltIn);

    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = paths.Database,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Pooling = pooling,
        DefaultTimeout = 5,
    }.ToString();

    public int SchemaVersion { get; private set; }

    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    public void Initialize()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(paths.Database)!);
        using var connection = Open();

        Execute(connection, "PRAGMA journal_mode = WAL;");
        Execute(connection, """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version    INTEGER PRIMARY KEY NOT NULL,
                name       TEXT NOT NULL,
                applied_utc TEXT NOT NULL
            );
            """);

        var current = ReadVersion(connection);
        foreach (var migration in _migrations.Where(m => m.Version > current))
        {
            Apply(connection, migration);
            current = migration.Version;
        }

        SchemaVersion = current;
        logger.LogInformation("Database ready at schema version {Version}", current);
    }

    private void Apply(SqliteConnection connection, StorageMigration migration)
    {
        using var transaction = connection.BeginTransaction();
        try
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = migration.Sql;
                command.ExecuteNonQuery();
            }

            using (var record = connection.CreateCommand())
            {
                record.Transaction = transaction;
                record.CommandText = "INSERT INTO schema_migrations (version, name, applied_utc) VALUES ($v, $n, $t);";
                record.Parameters.AddWithValue("$v", migration.Version);
                record.Parameters.AddWithValue("$n", migration.Name);
                record.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                record.ExecuteNonQuery();
            }

            transaction.Commit();
            logger.LogInformation("Applied database migration {Version} {Name}", migration.Version, migration.Name);
        }
        catch (SqliteException ex)
        {
            transaction.Rollback();
            logger.LogError(ex, "Database migration {Version} {Name} failed and was rolled back", migration.Version, migration.Name);
            throw;
        }
    }

    private static int ReadVersion(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_migrations;";
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static List<StorageMigration> Validate(IReadOnlyList<StorageMigration> migrations)
    {
        var ordered = migrations.OrderBy(m => m.Version).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].Version != i + 1)
            {
                throw new ArgumentException("Database migration versions must be 1, 2, 3… with no gaps or duplicates.", nameof(migrations));
            }
        }

        return ordered;
    }
}
