using Islet.Core.Tools;

namespace Islet.Core.Tests.Tools;

public sealed class MemoNamesTests
{
    [Fact]
    public void A_new_memo_is_named_by_its_local_start_time() =>
        MemoNames.ForNew(new DateTimeOffset(2026, 11, 5, 9, 7, 0, TimeSpan.FromHours(5.5))).ShouldBe("Memo 2026-11-05 09.07.m4a");

    [Theory]
    [InlineData("Shopping list", "Shopping list.m4a")]
    [InlineData("  call mom.m4a ", "call mom.m4a")]
    [InlineData("idea...", "idea.m4a")]
    [InlineData("Draft.M4A", "Draft.m4a")]
    public void A_rename_keeps_the_extension_and_trims(string wanted, string expected)
    {
        MemoNames.Rename(wanted, out var problem).ShouldBe(expected);
        problem.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a/b")]
    [InlineData(@"..\escape")]
    [InlineData("what?")]
    [InlineData("CON")]
    [InlineData("nul.m4a")]
    public void Names_Windows_cant_store_are_refused(string wanted)
    {
        MemoNames.Rename(wanted, out var problem).ShouldBeNull();
        problem.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void A_very_long_name_is_refused()
    {
        MemoNames.Rename(new string('a', 101), out var problem).ShouldBeNull();
        problem.ShouldBe("That name is too long.");
    }
}
