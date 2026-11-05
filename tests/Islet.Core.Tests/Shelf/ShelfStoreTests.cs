using Islet.Core.Shelf;
using Islet.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.Shelf;

public sealed class ShelfStoreTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 5, 9, 0, 0, TimeSpan.Zero);

    private readonly TempDirectory _temp = new();
    private readonly ShelfStore _store;

    public ShelfStoreTests()
    {
        var db = new IsletDatabase(_temp.Paths, NullLogger<IsletDatabase>.Instance, pooling: false);
        db.Initialize();
        _store = new ShelfStore(db);
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_drop_keeps_its_order_and_the_newest_drop_comes_first()
    {
        _store.Add([@"C:\a\one.png", @"C:\a\two.pdf"], T0);
        _store.Add([@"D:\b\three.txt"], T0.AddMinutes(1));
        _store.Load().Select(i => i.Name).ShouldBe(["three.txt", "two.pdf", "one.png"]);
    }

    [Fact]
    public void Dropping_a_path_again_moves_it_to_the_front_without_a_duplicate()
    {
        _store.Add([@"C:\a\one.png", @"C:\a\two.pdf"], T0);
        _store.Add([@"c:\A\ONE.png"], T0.AddMinutes(1));
        var items = _store.Load();
        items.Count.ShouldBe(2);
        items[0].Name.ShouldBe("one.png");
    }

    [Fact]
    public void Remove_clear_blank_paths_and_folders()
    {
        _store.Add([@"C:\a\one.png", " ", @"C:\Users\me\Downloads\"], T0);
        var items = _store.Load();
        items.Count.ShouldBe(2);
        items.ShouldContain(i => i.Name == "Downloads");
        _store.Remove(items.Single(i => i.Name == "one.png").Id);
        _store.Load().Single().Name.ShouldBe("Downloads");
        _store.Clear();
        _store.Load().ShouldBeEmpty();
    }

    [Fact]
    public void The_shelf_keeps_the_newest_items_up_to_the_cap()
    {
        _store.Add(Enumerable.Range(0, ShelfStore.MaxItems + 5).Select(i => $@"C:\f\{i:000}.txt"), T0);
        var items = _store.Load();
        items.Count.ShouldBe(ShelfStore.MaxItems);
        items[0].Name.ShouldBe($"{ShelfStore.MaxItems + 4:000}.txt");
        items.ShouldNotContain(i => i.Name == "000.txt");
    }
}
