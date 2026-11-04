using System.Globalization;
using System.Text.RegularExpressions;

namespace Islet.Core.Tests.Themes;

/// <summary>
/// Islet Icons replaces Segoe Fluent in the island, and WPF doesn't fall back from an embedded font,
/// so a glyph it doesn't map shows as an empty box. Every icon code point in the source must be in
/// scripts/make-icon-font.py's map (then rebuild the font).
/// </summary>
public sealed partial class IconFontTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void Every_icon_the_app_draws_is_in_the_icon_font()
    {
        var script = File.ReadAllText(Path.Combine(Root, "scripts", "make-icon-font.py"));
        var mapped = MapEntry().Matches(script).Select(m => int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToHashSet();
        var missing = new SortedDictionary<int, string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                         && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            foreach (Match m in Glyph().Matches(File.ReadAllText(file)))
            {
                var code = m.Value.Length == 1 ? m.Value[0] : int.Parse(m.Value[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);

                // Battery levels are computed (U+E850 + tenths) and all mapped.
                if (!mapped.Contains(code))
                {
                    missing.TryAdd(code, Path.GetFileName(file));
                }
            }
        }

        missing.Select(kv => $"U+{kv.Key:X4} ({kv.Value})").ShouldBeEmpty();
    }

    [GeneratedRegex(@"0x([0-9A-F]{4}):")]
    private static partial Regex MapEntry();

    [GeneratedRegex(@"[-]|\\u[Ee][0-9A-Fa-f]{3}")]
    private static partial Regex Glyph();
}
