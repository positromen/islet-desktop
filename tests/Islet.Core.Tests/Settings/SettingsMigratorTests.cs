using System.Text.Json.Nodes;
using Islet.Core.Settings;

namespace Islet.Core.Tests.Settings;

public class SettingsMigratorTests
{
    [Fact]
    public void Migrations_run_in_version_order_and_stamp_the_version()
    {
        var log = new List<int>();
        ISettingsMigration[] migrations = [new Step(2, log), new Step(0, log), new Step(1, log)];
        var root = new JsonObject();

        SettingsMigrator.Migrate(root, targetVersion: 3, migrations);

        log.ShouldBe([0, 1, 2]);
        SettingsMigrator.ReadVersion(root).ShouldBe(3);
    }

    [Fact]
    public void Migration_starts_from_the_file_version()
    {
        var log = new List<int>();
        var root = new JsonObject { ["schemaVersion"] = 1 };

        SettingsMigrator.Migrate(root, targetVersion: 2, [new Step(0, log), new Step(1, log)]);

        log.ShouldBe([1]);
    }

    [Fact]
    public void Missing_step_throws()
    {
        var root = new JsonObject();

        Should.Throw<SettingsMigrationException>(() => SettingsMigrator.Migrate(root, 2, [new Step(0, [])]));
    }

    [Fact]
    public void Non_numeric_version_throws()
    {
        var root = new JsonObject { ["schemaVersion"] = "one" };

        Should.Throw<SettingsMigrationException>(() => SettingsMigrator.ReadVersion(root));
    }

    [Fact]
    public void Built_in_v0_to_v1_keeps_an_existing_general_value()
    {
        var root = new JsonObject
        {
            ["startWithWindows"] = true,
            ["general"] = new JsonObject { ["startWithWindows"] = false },
        };

        SettingsMigrator.Migrate(root, 1, SettingsMigrator.BuiltIn);

        root["general"]!["startWithWindows"]!.GetValue<bool>().ShouldBeFalse();
        root.ContainsKey("startWithWindows").ShouldBeFalse();
    }

    private sealed class Step(int from, List<int> log) : ISettingsMigration
    {
        public int FromVersion => from;

        public void Apply(JsonObject root) => log.Add(from);
    }
}
