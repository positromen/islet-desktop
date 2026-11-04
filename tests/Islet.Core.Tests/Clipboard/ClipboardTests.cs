using System.Diagnostics;
using System.Text;
using Islet.Core.Clipboard;
using Islet.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.Clipboard;

public sealed class ClipboardTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private readonly TempDirectory _temp = new();
    private readonly IsletDatabase _db;
    private readonly byte[] _key = ClipboardCrypto.NewKey();
    private readonly ClipboardCrypto _crypto;

    public ClipboardTests()
    {
        _db = new IsletDatabase(_temp.Paths, NullLogger<IsletDatabase>.Instance, pooling: false);
        _db.Initialize();
        _crypto = new ClipboardCrypto(_key);
    }

    public void Dispose()
    {
        _crypto.Dispose();
        _temp.Dispose();
    }

    private ClipboardStore Store(ClipboardCrypto? crypto = null) => new(_db, crypto ?? _crypto);

    [Fact]
    public void Every_kind_round_trips_through_the_store()
    {
        var store = Store();
        store.Add(ClipboardContent.FromText("hello world")!, T0);
        store.Add(ClipboardContent.FromText("https://example.com/page?q=1")!, T0.AddSeconds(1));
        store.Add(ClipboardContent.FromImage(Png)!, T0.AddSeconds(2));
        store.Add(ClipboardContent.FromFiles([@"C:\Users\me\report.pdf", @"C:\Users\me\photo.png"])!, T0.AddSeconds(3));

        var items = Store().Load(10);
        items.Select(i => i.Kind).ShouldBe([ClipboardKind.Files, ClipboardKind.Image, ClipboardKind.Link, ClipboardKind.Text]);
        items[0].Content.Files.ShouldBe([@"C:\Users\me\report.pdf", @"C:\Users\me\photo.png"]);
        items[1].Content.Png.ShouldBe(Png);
        items[2].Content.Text.ShouldBe("https://example.com/page?q=1");
        items[3].Content.Text.ShouldBe("hello world");
    }

    [Fact]
    public void The_database_file_never_holds_the_text()
    {
        Store().Add(ClipboardContent.FromText("correct horse battery staple")!, T0);
        using (var connection = _db.Open())
        using (var checkpoint = connection.CreateCommand())
        {
            checkpoint.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            checkpoint.ExecuteNonQuery();
        }

        foreach (var file in Directory.GetFiles(Path.GetDirectoryName(_temp.Paths.Database)!))
        {
            var bytes = File.ReadAllBytes(file);
            Encoding.UTF8.GetString(bytes).ShouldNotContain("horse battery");
            Encoding.Unicode.GetString(bytes).ShouldNotContain("horse battery");
        }
    }

    [Fact]
    public void Another_key_reads_nothing()
    {
        Store().Add(ClipboardContent.FromText("secret")!, T0);
        using var other = new ClipboardCrypto(ClipboardCrypto.NewKey());
        Store(other).Load(10).ShouldBeEmpty();
    }

    [Fact]
    public void Copying_the_same_thing_again_moves_it_up_instead_of_storing_it_twice()
    {
        var store = Store();
        var first = store.Add(ClipboardContent.FromText("again")!, T0);
        store.Add(ClipboardContent.FromText("other")!, T0.AddMinutes(1));
        var repeat = store.Add(ClipboardContent.FromText("again")!, T0.AddMinutes(2));
        repeat.Id.ShouldBe(first.Id);
        store.Load(10).Select(i => i.Content.Text).ShouldBe(["again", "other"]);
    }

    [Fact]
    public void Two_hundred_items_survive_a_restart_and_retention_trims_the_oldest_unpinned()
    {
        var store = Store();
        var pinned = store.Add(ClipboardContent.FromText("keep me")!, T0.AddDays(-60));
        store.SetPinned(pinned.Id, true);
        for (var i = 0; i < 230; i++)
        {
            store.Add(ClipboardContent.FromText($"item {i}")!, T0.AddMinutes(i));
        }

        store.Trim(200, TimeSpan.FromDays(30), T0.AddDays(1)).ShouldBe(30);
        using var restarted = new ClipboardCrypto(_key);
        var items = Store(restarted).Load(1000);
        items.Count.ShouldBe(201);
        items[0].Content.Text.ShouldBe("keep me");
        items[1].Content.Text.ShouldBe("item 229");
        items[^1].Content.Text.ShouldBe("item 30");

        // Thirty days later only the pinned one is left.
        Store(restarted).Trim(200, TimeSpan.FromDays(30), T0.AddDays(40));
        Store(restarted).Load(1000).Select(i => i.Content.Text).ShouldBe(["keep me"]);
    }

    [Theory]
    [InlineData(true, false, null, true)]
    [InlineData(false, true, null, true)]
    [InlineData(false, false, 0u, true)]
    [InlineData(false, false, 1u, false)]
    [InlineData(false, false, null, false)]
    public void Copies_their_app_marks_as_secret_are_skipped(bool exclude, bool viewerIgnore, uint? history, bool sensitive) =>
        ClipboardPolicy.IsSensitive(exclude, viewerIgnore, history).ShouldBe(sensitive);

    [Theory]
    [InlineData("https://example.com", ClipboardKind.Link)]
    [InlineData("  http://docs.example.org/a/b  ", ClipboardKind.Link)]
    [InlineData("see https://example.com", ClipboardKind.Text)]
    [InlineData("ftp://example.com", ClipboardKind.Text)]
    [InlineData("https://localhost", ClipboardKind.Text)]
    public void Single_web_addresses_are_links(string text, ClipboardKind kind) => ClipboardContent.FromText(text)!.Kind.ShouldBe(kind);

    [Fact]
    public void Descriptions_never_carry_the_content()
    {
        ClipboardContent.FromText("my password 1234")!.Describe().ShouldBe("text, 16 chars");
        ClipboardContent.FromText("https://bank.example.com/account")!.Describe().ShouldBe("link");
        ClipboardContent.FromFiles([@"C:\private\diary.docx"])!.Describe().ShouldBe("1 file");
        ClipboardContent.FromText(" ").ShouldBeNull();
        ClipboardContent.FromText(new string('a', 200_000))!.Text!.Length.ShouldBe(ClipboardContent.MaxTextChars);
    }

    [Fact]
    public void Search_matches_every_word_ignoring_case_and_accents_and_filters_by_kind()
    {
        var history = new ClipboardHistory();
        history.Reset([
            new ClipboardEntry(1, T0, false, ClipboardContent.FromText("Café menu for Friday")!),
            new ClipboardEntry(2, T0.AddMinutes(1), false, ClipboardContent.FromText("https://example.com/menu")!),
            new ClipboardEntry(3, T0.AddMinutes(2), false, ClipboardContent.FromFiles([@"C:\docs\Menu.pdf"])!),
        ]);
        history.Search("cafe FRIDAY").Select(e => e.Id).ShouldBe([1L]);
        history.Search("menu").Select(e => e.Id).ShouldBe([3L, 2L, 1L]);
        history.Search("menu", ClipboardKind.Link).Select(e => e.Id).ShouldBe([2L]);
        history.SetPinned(1, true);
        history.Search(null)[0].Id.ShouldBe(1);
    }

    [Fact]
    public void Search_over_two_thousand_items_answers_in_under_50_ms()
    {
        var history = new ClipboardHistory();
        history.Reset(Enumerable.Range(0, ClipboardHistory.Cap).Select(i =>
            new ClipboardEntry(i, T0.AddSeconds(i), false, ClipboardContent.FromText($"line {i} of some copied paragraph text with several words in it")!)));
        history.Search("warm").Count.ShouldBe(0);
        var clock = Stopwatch.StartNew();
        foreach (var query in new[] { "p", "pa", "par", "para", "parag 19", "words 1999" })
        {
            history.Search(query);
        }

        (clock.Elapsed.TotalMilliseconds / 6).ShouldBeLessThan(50);
        // Words match in any order.
        history.Search("words 1999").Count.ShouldBe(1);
        history.Search("1999 words").Count.ShouldBe(1);
    }
}
