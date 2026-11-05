using Islet.Core.Input;

namespace Islet.Core.Tests.Input;

public sealed class ShortcutsTests
{
    private static ShortcutDefinition Snip => Shortcuts.All.Single(s => s.Id == "shortcut.snip");

    [Fact]
    public void Defaults_apply_until_the_owner_changes_or_turns_one_off()
    {
        Shortcuts.Effective(Snip, null).ShouldBe(KeyChord.Parse("Ctrl+Alt+X"));
        Shortcuts.Effective(Snip, new Dictionary<string, string> { ["shortcut.snip"] = "Ctrl+Shift+F9" }).ShouldBe(KeyChord.Parse("Ctrl+Shift+F9"));
        Shortcuts.Effective(Snip, new Dictionary<string, string> { ["shortcut.snip"] = "" }).ShouldBeNull();
        Shortcuts.Effective(Snip, new Dictionary<string, string> { ["shortcut.snip"] = "Ctrl+Alt+Nonsense" }).ShouldBe(Snip.Default);
    }

    [Fact]
    public void Every_default_is_unique_and_has_a_modifier()
    {
        Shortcuts.All.Select(s => s.Default).ShouldBeUnique();
        Shortcuts.All.Select(s => s.Id).ShouldBeUnique();
        foreach (var s in Shortcuts.All)
        {
            Shortcuts.Problem(s.Id, s.Default, null).ShouldBeNull();
        }
    }

    [Fact]
    public void A_chord_another_islet_shortcut_uses_is_refused_by_name()
    {
        Shortcuts.Problem("shortcut.snip", KeyChord.Parse("Ctrl+Alt+V"), null).ShouldBe("Ctrl+Alt+V already opens \"Clipboard history\".");

        // Once clipboard history moves elsewhere, its old chord is free for snip.
        var moved = new Dictionary<string, string> { ["shortcut.clipboard"] = "Ctrl+Alt+B" };
        Shortcuts.Problem("shortcut.snip", KeyChord.Parse("Ctrl+Alt+V"), moved).ShouldBeNull();

        // A shortcut turned off holds nothing.
        var off = new Dictionary<string, string> { ["shortcut.clipboard"] = "" };
        Shortcuts.Problem("shortcut.snip", KeyChord.Parse("Ctrl+Alt+V"), off).ShouldBeNull();
    }

    [Theory]
    [InlineData("Shift+A")]
    [InlineData("F5")]
    public void A_chord_without_ctrl_alt_or_win_is_refused(string chord) =>
        Shortcuts.Problem("shortcut.snip", KeyChord.Parse(chord), null).ShouldNotBeNull();
}
