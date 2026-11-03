using System.Text.Json.Nodes;
using Islet.Core.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.Settings;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private SettingsService NewService() => new(_temp.Paths, NullLogger<SettingsService>.Instance);

    private string[] Backups() =>
        Directory.Exists(_temp.Paths.Backups) ? Directory.GetFiles(_temp.Paths.Backups) : [];

    [Fact]
    public void Missing_file_loads_defaults_and_writes_them()
    {
        var service = NewService();

        service.Load();

        service.Current.ShouldBe(new IsletSettings());
        service.LoadWarning.ShouldBeNull();
        var json = JsonNode.Parse(File.ReadAllText(_temp.Paths.SettingsFile))!;
        json["schemaVersion"]!.GetValue<int>().ShouldBe(IsletSettings.CurrentSchemaVersion);
    }

    [Fact]
    public void Update_survives_a_restart()
    {
        var first = NewService();
        first.Load();

        first.Update(s => s with { General = s.General with { StartWithWindows = true, StartDelaySeconds = 20 } });

        var second = NewService();
        second.Load();
        second.Current.General.StartWithWindows.ShouldBeTrue();
        second.Current.General.StartDelaySeconds.ShouldBe(20);
    }

    [Fact]
    public void Update_raises_changed_with_previous_and_current()
    {
        var service = NewService();
        service.Load();
        SettingsChangedEventArgs? args = null;
        service.Changed += (_, e) => args = e;

        service.Update(s => s with { General = s.General with { StartWithWindows = true } });

        args.ShouldNotBeNull();
        args.Previous.General.StartWithWindows.ShouldBeFalse();
        args.Current.General.StartWithWindows.ShouldBeTrue();
    }

    [Fact]
    public void Update_that_changes_nothing_raises_nothing()
    {
        var service = NewService();
        service.Load();
        var raised = false;
        service.Changed += (_, _) => raised = true;

        service.Update(s => s with { });

        raised.ShouldBeFalse();
    }

    [Fact]
    public void Out_of_range_delay_is_clamped()
    {
        var service = NewService();
        service.Load();

        service.Update(s => s with { General = s.General with { StartDelaySeconds = 9999 } });

        service.Current.General.StartDelaySeconds.ShouldBe(GeneralSettings.MaxStartDelaySeconds);
    }

    [Fact]
    public void Save_leaves_no_temp_file()
    {
        var service = NewService();
        service.Load();

        service.Update(s => s with { General = s.General with { StartWithWindows = true } });

        File.Exists(_temp.Paths.SettingsFile + ".tmp").ShouldBeFalse();
    }

    [Fact]
    public void Version_0_file_is_migrated_and_backed_up()
    {
        File.WriteAllText(_temp.Paths.SettingsFile, """{ "startWithWindows": true, "startDelaySeconds": 15 }""");
        var service = NewService();

        service.Load();

        service.Current.General.StartWithWindows.ShouldBeTrue();
        service.Current.General.StartDelaySeconds.ShouldBe(15);
        service.LoadWarning.ShouldBeNull();
        Backups().ShouldHaveSingleItem().ShouldContain("settings.v0-");
        var json = JsonNode.Parse(File.ReadAllText(_temp.Paths.SettingsFile))!;
        json["schemaVersion"]!.GetValue<int>().ShouldBe(1);
        json["startWithWindows"].ShouldBeNull();
    }

    [Fact]
    public void Corrupt_file_is_backed_up_and_defaults_load_with_a_warning()
    {
        File.WriteAllText(_temp.Paths.SettingsFile, "{ this is not json");
        var service = NewService();

        service.Load();

        service.Current.ShouldBe(new IsletSettings());
        service.LoadWarning.ShouldNotBeNull().ShouldContain("defaults are loaded");
        var backup = Backups().ShouldHaveSingleItem();
        backup.ShouldContain("settings.corrupt-");
        File.ReadAllText(backup).ShouldBe("{ this is not json");
    }

    [Fact]
    public void Non_object_file_counts_as_corrupt()
    {
        File.WriteAllText(_temp.Paths.SettingsFile, "[1, 2, 3]");
        var service = NewService();

        service.Load();

        service.LoadWarning.ShouldNotBeNull();
        Backups().ShouldHaveSingleItem();
    }

    [Fact]
    public void File_from_a_newer_build_is_backed_up_and_defaults_load()
    {
        File.WriteAllText(_temp.Paths.SettingsFile, """{ "schemaVersion": 99, "general": { "startWithWindows": true } }""");
        var service = NewService();

        service.Load();

        service.Current.General.StartWithWindows.ShouldBeFalse();
        service.LoadWarning.ShouldNotBeNull();
        File.ReadAllText(Backups().ShouldHaveSingleItem()).ShouldContain("99");
    }

    [Fact]
    public void Unknown_properties_are_ignored()
    {
        File.WriteAllText(_temp.Paths.SettingsFile, """{ "schemaVersion": 1, "future": 1, "general": { "startWithWindows": true } }""");
        var service = NewService();

        service.Load();

        service.Current.General.StartWithWindows.ShouldBeTrue();
        service.LoadWarning.ShouldBeNull();
    }
}
