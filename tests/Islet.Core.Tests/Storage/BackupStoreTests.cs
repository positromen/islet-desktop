using Islet.Core.Shelf;
using Islet.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Storage;

public sealed class BackupStoreTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 5, 6, 0, 0, TimeSpan.Zero));
    private readonly IsletDatabase _db;
    private readonly BackupStore _backups;

    public BackupStoreTests()
    {
        _db = new IsletDatabase(_temp.Paths, NullLogger<IsletDatabase>.Instance, pooling: false);
        _db.Initialize();
        _backups = new BackupStore(_temp.Paths, _db, _time);
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_backup_holds_the_settings_and_a_copy_of_the_database()
    {
        File.WriteAllText(_temp.Paths.SettingsFile, """{ "schemaVersion": 1 }""");
        new ShelfStore(_db).Add([@"C:\a\one.png"], _time.GetUtcNow());

        var backup = _backups.Create("daily");
        backup.Reason.ShouldBe("daily");
        backup.Taken.ShouldBe(_time.GetUtcNow());
        File.ReadAllText(backup.SettingsFile).ShouldContain("schemaVersion");
        File.Exists(backup.DatabaseFile).ShouldBeTrue();
        backup.Bytes.ShouldBeGreaterThan(0);
        _backups.List().Single().Folder.ShouldBe(backup.Folder);
    }

    [Fact]
    public void Restoring_the_database_brings_back_what_was_there()
    {
        var shelf = new ShelfStore(_db);
        shelf.Add([@"C:\a\kept.png"], _time.GetUtcNow());
        var backup = _backups.Create("manual");

        shelf.Clear();
        shelf.Add([@"C:\a\later.png"], _time.GetUtcNow());
        _backups.RestoreDatabase(backup);

        shelf.Load().Select(i => i.Name).ShouldBe(["kept.png"]);
    }

    [Fact]
    public void Only_the_newest_seven_are_kept_and_today_is_known()
    {
        for (var day = 0; day < 9; day++)
        {
            _backups.Create("daily");
            _time.Advance(TimeSpan.FromDays(1));
        }

        var all = _backups.List();
        all.Count.ShouldBe(BackupStore.Keep);
        all[0].Taken.ShouldBeGreaterThan(all[^1].Taken);
        _backups.HasOneFromToday(TimeZoneInfo.Utc).ShouldBeFalse();
        _backups.Create("manual");
        _backups.HasOneFromToday(TimeZoneInfo.Utc).ShouldBeTrue();
    }

    [Fact]
    public void Two_backups_in_the_same_second_both_survive()
    {
        var a = _backups.Create("manual");
        var b = _backups.Create("before restore");
        a.Folder.ShouldNotBe(b.Folder);
        b.Reason.ShouldBe("before restore");
        _backups.List().Count.ShouldBe(2);
    }

    [Fact]
    public void A_requested_restore_is_applied_at_the_next_start_and_only_once()
    {
        File.WriteAllText(_temp.Paths.SettingsFile, """{ "schemaVersion": 1, "general": { "a": 1 } }""");
        var shelf = new ShelfStore(_db);
        shelf.Add([@"C:\kept.png"], _time.GetUtcNow());
        var backup = _backups.Create("manual");

        File.WriteAllText(_temp.Paths.SettingsFile, """{ "schemaVersion": 1, "general": { "a": 2 }, "island": {} }""");
        shelf.Clear();
        _backups.SettingsDifferences(backup).ShouldBe(["general", "island"]);

        _time.Advance(TimeSpan.FromSeconds(5));
        _backups.RequestRestore(backup);
        _backups.RestorePending.ShouldBeTrue();
        _backups.List().Count.ShouldBe(2);

        BackupStore.ApplyPendingRestore(_temp.Paths)!.Folder.ShouldBe(backup.Folder);
        File.ReadAllText(_temp.Paths.SettingsFile).ShouldContain("\"a\": 1");
        shelf.Load().Select(i => i.Name).ShouldBe(["kept.png"]);
        BackupStore.ApplyPendingRestore(_temp.Paths).ShouldBeNull();
    }

    [Fact]
    public void A_marker_pointing_outside_the_backups_is_ignored()
    {
        Directory.CreateDirectory(_temp.Paths.Backups);
        File.WriteAllText(Path.Combine(_temp.Paths.Backups, "restore-pending"), @"..\..\elsewhere");
        BackupStore.ApplyPendingRestore(_temp.Paths).ShouldBeNull();
        File.Exists(Path.Combine(_temp.Paths.Backups, "restore-pending")).ShouldBeFalse();
    }
}
