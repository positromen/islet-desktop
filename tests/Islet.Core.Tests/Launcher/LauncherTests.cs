using Islet.Core.Launcher;
using Islet.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.Launcher;

public sealed class LauncherTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    private static readonly AppEntry[] Apps =
    [
        App("Visual Studio Code"),
        App("Visual Studio 2022"),
        App("Notepad"),
        App("Notepad++"),
        App("Windows PowerShell"),
        App("PowerPoint"),
        App("Microsoft Edge"),
        App("Spotify"),
        App("Settings", AppKind.Packaged),
        App("Paint", AppKind.Packaged),
        App("Calculator", AppKind.Packaged),
        App("Command Prompt"),
    ];

    private readonly TempDirectory _temp = new();
    private readonly IsletDatabase _db;

    public LauncherTests()
    {
        _db = new IsletDatabase(_temp.Paths, NullLogger<IsletDatabase>.Instance, pooling: false);
        _db.Initialize();
    }

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("notepad", "Notepad")]
    [InlineData("note", "Notepad")]
    [InlineData("vsc", "Visual Studio Code")]
    [InlineData("vis code", "Visual Studio Code")]
    [InlineData("code", "Visual Studio Code")]
    [InlineData("edge", "Microsoft Edge")]
    [InlineData("spo", "Spotify")]
    [InlineData("shell", "Windows PowerShell")]
    [InlineData("cmd", "Command Prompt")]
    [InlineData("calc", "Calculator")]
    [InlineData("NOTEPAD++", "Notepad++")]
    public void The_expected_app_ranks_first(string query, string expected) =>
        Top(query).ShouldBe(expected);

    [Fact]
    public void Letters_that_are_not_in_the_name_match_nothing()
    {
        Ranker.Match("xyz", "Notepad").ShouldBeNull();
        Ranker.Rank("zzqq", Apps, Empty, Now).ShouldBeEmpty();
    }

    [Fact]
    public void Better_kinds_of_match_score_higher()
    {
        var exact = Ranker.Match("paint", "Paint")!.Value;
        var prefix = Ranker.Match("pain", "Paint")!.Value;
        var word = Ranker.Match("studio", "Visual Studio Code")!.Value;
        var initials = Ranker.Match("vsc", "Visual Studio Code")!.Value;
        var inside = Ranker.Match("tif", "Spotify")!.Value;
        var scattered = Ranker.Match("sptf", "Spotify")!.Value;
        exact.ShouldBeGreaterThan(prefix);
        prefix.ShouldBeGreaterThan(word);
        word.ShouldBeGreaterThan(initials);
        initials.ShouldBeGreaterThan(inside);
        inside.ShouldBeGreaterThan(scattered);
    }

    [Fact]
    public void Habit_reorders_close_matches_but_never_beats_a_much_better_one()
    {
        // "visual studio" matches both as a prefix; the one used daily wins.
        var history = new Dictionary<string, LaunchStats> { ["Visual Studio 2022"] = new(10, Now.AddMinutes(-5)) };
        Ranker.Rank("visual studio", Apps, history, Now)[0].Entry.Name.ShouldBe("Visual Studio 2022");

        // A habit can't lift a word match (Windows PowerShell) above a name prefix (PowerPoint).
        var heavy = new Dictionary<string, LaunchStats> { ["Windows PowerShell"] = new(50, Now) };
        Ranker.Rank("power", Apps, heavy, Now)[0].Entry.Name.ShouldBe("PowerPoint");
    }

    [Fact]
    public void An_empty_query_lists_the_used_apps_by_habit()
    {
        var history = new Dictionary<string, LaunchStats>
        {
            ["Spotify"] = new(2, Now.AddDays(-3)),
            ["Paint"] = new(9, Now.AddMinutes(-1)),
        };
        Ranker.Rank(string.Empty, Apps, history, Now).Select(r => r.Entry.Name).ShouldBe(["Paint", "Spotify"]);
    }

    [Fact]
    public void Keywords_match_but_weaker_than_the_name()
    {
        var bluetooth = new AppEntry("Bluetooth & devices", "ms-settings:bluetooth", AppKind.Setting, ["bluetooth", "headphones", "mouse"]);
        var entries = Apps.Append(bluetooth).ToList();
        Ranker.Rank("headphones", entries, Empty, Now)[0].Entry.ShouldBe(bluetooth);
        Ranker.Match("headphones", bluetooth.Name).ShouldBeNull();
    }

    [Fact]
    public void Normalize_drops_case_accents_and_separators()
    {
        Ranker.Normalize("  Café_Über--App ").ShouldBe("cafe uber app");
        Ranker.Words("PowerShell ISE").ShouldBe(["power", "shell", "ise"]);
    }

    [Fact]
    public void History_counts_launches_and_keeps_the_last_time()
    {
        var store = new LaunchHistory(_db);
        store.Record("Notepad", Now.AddHours(-2));
        store.Record("Notepad", Now);
        store.Record("Paint", Now.AddDays(-1));
        var history = store.Load();
        history["Notepad"].ShouldBe(new LaunchStats(2, Now));
        history["Paint"].Count.ShouldBe(1);
        store.Clear();
        store.Load().ShouldBeEmpty();
    }

    private static Dictionary<string, LaunchStats> Empty => [];

    private static AppEntry App(string name, AppKind kind = AppKind.Desktop) => new(name, name, kind);

    private static string? Top(string query) => Ranker.Rank(query, Apps, Empty, Now).FirstOrDefault()?.Entry.Name;
}
