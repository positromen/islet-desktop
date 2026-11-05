using Islet.Core.Launcher;

namespace Islet.Core.Tests.Launcher;

public sealed class SettingsCatalogTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 12, 0, 0, TimeSpan.Zero);

    // Apps that share words with Settings pages, so the test covers the mix the launcher really ranks.
    private static readonly AppEntry[] Apps =
    [
        new("Sound Recorder", "Microsoft.WindowsSoundRecorder!App", AppKind.Packaged),
        new("Bluetooth File Transfer", "fsquirt.exe", AppKind.Desktop),
        new("Display Driver Uninstaller", "ddu.exe", AppKind.Desktop),
        new("Notepad", "Microsoft.WindowsNotepad!App", AppKind.Packaged),
    ];

    [Fact]
    public void The_catalog_loads_with_well_formed_unique_pages()
    {
        var all = SettingsCatalog.All;
        all.Count.ShouldBeGreaterThan(50);
        all.ShouldAllBe(e => e.Kind == AppKind.Setting && e.Target.StartsWith("ms-settings:", StringComparison.Ordinal) && !e.Target.Contains(' ', StringComparison.Ordinal));
        all.ShouldAllBe(e => e.Keywords != null && e.Keywords.Count > 0);
        all.Select(e => e.Name).ShouldBeUnique(StringComparer.OrdinalIgnoreCase);
        all.Select(e => e.Target).ShouldBeUnique(StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("bluetooth", "ms-settings:bluetooth")]
    [InlineData("wifi", "ms-settings:network-wifi")]
    [InlineData("display", "ms-settings:display")]
    [InlineData("sound", "ms-settings:sound")]
    [InlineData("wallpaper", "ms-settings:personalization-background")]
    [InlineData("uninstall", "ms-settings:appsfeatures")]
    [InlineData("dark mode", "ms-settings:personalization-colors")]
    [InlineData("windows update", "ms-settings:windowsupdate")]
    [InlineData("night light", "ms-settings:nightlight")]
    public void The_right_page_ranks_first(string query, string uri) =>
        Ranker.Rank(query, Apps.Concat(SettingsCatalog.All), new Dictionary<string, LaunchStats>(), Now)[0].Entry.Target.ShouldBe(uri);

    [Fact]
    public void Apps_still_win_their_own_names()
    {
        Ranker.Rank("notepad", Apps.Concat(SettingsCatalog.All), new Dictionary<string, LaunchStats>(), Now)[0].Entry.Name.ShouldBe("Notepad");
        Ranker.Rank("sound recorder", Apps.Concat(SettingsCatalog.All), new Dictionary<string, LaunchStats>(), Now)[0].Entry.Name.ShouldBe("Sound Recorder");
    }
}
