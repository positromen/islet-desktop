using Islet.Core.Input;

namespace Islet.Core.Tests.Input;

public class KeyChordTests
{
    [Theory]
    [InlineData("Ctrl+Alt+I", KeyModifiers.Control | KeyModifiers.Alt, 'I')]
    [InlineData("ctrl + shift + f5", KeyModifiers.Control | KeyModifiers.Shift, 0x74)]
    [InlineData("Win+Space", KeyModifiers.Windows, 0x20)]
    [InlineData("Alt+7", KeyModifiers.Alt, '7')]
    public void Parses_modifiers_and_key(string text, KeyModifiers modifiers, int key)
    {
        var chord = KeyChord.Parse(text);

        chord.Modifiers.ShouldBe(modifiers);
        chord.Key.ShouldBe(key);
    }

    [Theory]
    [InlineData("Ctrl+Alt+I")]
    [InlineData("Ctrl+Alt+Shift+D")]
    [InlineData("Ctrl+F12")]
    [InlineData("Win+Space")]
    public void Round_trips_to_the_same_text(string text) =>
        KeyChord.Parse(text).ToString().ShouldBe(text);

    [Theory]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+Enterr")]
    [InlineData("F25")]
    public void Rejects_bad_text(string text) =>
        Should.Throw<FormatException>(() => KeyChord.Parse(text));

    [Fact]
    public void Ctrl_alt_chords_are_flagged_as_altgr()
    {
        KeyChord.ToggleIsland.UsesAltGr.ShouldBeTrue();
        KeyChord.Parse("Ctrl+Shift+I").UsesAltGr.ShouldBeFalse();
    }
}
