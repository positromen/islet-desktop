using Islet.Core.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.Storage;

public sealed class IsletDatabaseTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private IsletDatabase NewDatabase(IReadOnlyList<StorageMigration>? migrations = null) =>
        new(_temp.Paths, NullLogger<IsletDatabase>.Instance, migrations, pooling: false);

    private static T Scalar<T>(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (T)command.ExecuteScalar()!;
    }

    [Fact]
    public void Initialize_creates_the_file_in_wal_mode()
    {
        var db = NewDatabase();

        db.Initialize();

        File.Exists(_temp.Paths.Database).ShouldBeTrue();
        using var connection = db.Open();
        Scalar<string>(connection, "PRAGMA journal_mode;").ShouldBe("wal");
    }

    [Fact]
    public void Built_in_schema_has_app_meta()
    {
        var db = NewDatabase();

        db.Initialize();

        db.SchemaVersion.ShouldBe(IsletDatabase.BuiltIn.Count);
        using var connection = db.Open();
        Scalar<long>(connection, "SELECT COUNT(*) FROM app_meta WHERE key = 'created_utc';").ShouldBe(1);
    }

    [Fact]
    public void Migrations_apply_once_across_restarts()
    {
        StorageMigration[] migrations =
        [
            new(1, "one", "CREATE TABLE t (x INTEGER);"),
            new(2, "two", "INSERT INTO t VALUES (1);"),
        ];

        NewDatabase(migrations).Initialize();
        var again = NewDatabase(migrations);
        again.Initialize();

        again.SchemaVersion.ShouldBe(2);
        using var connection = again.Open();
        Scalar<long>(connection, "SELECT COUNT(*) FROM t;").ShouldBe(1);
        Scalar<long>(connection, "SELECT COUNT(*) FROM schema_migrations;").ShouldBe(2);
    }

    [Fact]
    public void New_migration_applies_on_top_of_an_existing_database()
    {
        NewDatabase([new(1, "one", "CREATE TABLE t (x INTEGER);")]).Initialize();

        var upgraded = NewDatabase([new(1, "one", "CREATE TABLE t (x INTEGER);"), new(2, "two", "ALTER TABLE t ADD COLUMN y TEXT;")]);
        upgraded.Initialize();

        upgraded.SchemaVersion.ShouldBe(2);
    }

    [Fact]
    public void Failing_migration_rolls_back_and_keeps_earlier_ones()
    {
        StorageMigration[] migrations =
        [
            new(1, "one", "CREATE TABLE t (x INTEGER);"),
            new(2, "broken", "CREATE TABLE half (x INTEGER); THIS IS NOT SQL;"),
        ];
        var db = NewDatabase(migrations);

        Should.Throw<SqliteException>(db.Initialize);

        using var connection = db.Open();
        Scalar<long>(connection, "SELECT MAX(version) FROM schema_migrations;").ShouldBe(1);
        Scalar<long>(connection, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'half';").ShouldBe(0);
    }

    [Fact]
    public void Gaps_in_versions_are_rejected()
    {
        Should.Throw<ArgumentException>(() => NewDatabase([new(1, "a", "SELECT 1;"), new(3, "c", "SELECT 1;")]));
    }
}
