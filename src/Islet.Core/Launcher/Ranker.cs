using System.Globalization;
using System.Text;

namespace Islet.Core.Launcher;

/// <summary>
/// TLS-23: fuzzy ranking. A whole-name or prefix match beats a word start, which beats initials
/// ("vsc" for Visual Studio Code), a substring and finally scattered letters. Launch count and
/// recency only add to an entry that already matches, so a habit never surfaces a non-match.
/// </summary>
public static class Ranker
{
    /// <summary>How well <paramref name="query"/> matches <paramref name="name"/>, or null for no match.</summary>
    public static double? Match(string query, string name)
    {
        var q = Normalize(query);
        var n = Normalize(name);
        if (q.Length == 0 || n.Length == 0)
        {
            return null;
        }

        if (n == q)
        {
            return 1000;
        }

        if (n.StartsWith(q, StringComparison.Ordinal))
        {
            return 900 - Math.Min(n.Length - q.Length, 50);
        }

        var words = Words(name);
        for (var i = 0; i < words.Count; i++)
        {
            if (words[i].StartsWith(q, StringComparison.Ordinal))
            {
                return 700 - Math.Min(i * 10, 50);
            }
        }

        if (q.Length >= 2 && words.Count >= 2 && string.Concat(words.Select(w => w[0])).StartsWith(q, StringComparison.Ordinal))
        {
            return 650;
        }

        // "vis code": every query word starts a name word, in order.
        var parts = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2 && InOrder(parts, words))
        {
            return 600;
        }

        if (n.Contains(q, StringComparison.Ordinal))
        {
            return 500 - Math.Min(n.IndexOf(q, StringComparison.Ordinal), 50);
        }

        return q.Length >= 2 ? Scattered(q.Replace(" ", string.Empty, StringComparison.Ordinal), n, words) : null;
    }

    /// <summary>The best <paramref name="max"/> matches; an empty query lists the most used and recent.</summary>
    public static List<RankedEntry> Rank(string query, IEnumerable<AppEntry> entries, IReadOnlyDictionary<string, LaunchStats> history, DateTimeOffset now, int max = 8)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(history);
        var ranked = new List<RankedEntry>();
        var empty = Normalize(query).Length == 0;
        foreach (var entry in entries)
        {
            var stats = history.GetValueOrDefault(entry.Target);
            double? score;
            if (empty)
            {
                score = stats is null ? null : 0;
            }
            else
            {
                score = Match(query, entry.Name);
                foreach (var keyword in entry.Keywords ?? [])
                {
                    // A keyword is a weaker hint than the name itself.
                    if (Match(query, keyword) is { } k && (score is null || k - 100 > score))
                    {
                        score = k - 100;
                    }
                }
            }

            if (score is { } s)
            {
                ranked.Add(new RankedEntry(entry, s + Habit(stats, now)));
            }
        }

        return ranked
            .OrderByDescending(r => r.Score)
            .ThenBy(r => r.Entry.Name.Length)
            .ThenBy(r => r.Entry.Name, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
    }

    /// <summary>Up to 80 for use and 60 for recency: enough to reorder close matches, not to beat a better one.</summary>
    public static double Habit(LaunchStats? stats, DateTimeOffset now)
    {
        if (stats is null)
        {
            return 0;
        }

        var since = now - stats.Last;
        var recent = since < TimeSpan.FromHours(1) ? 60 : since < TimeSpan.FromDays(1) ? 40 : since < TimeSpan.FromDays(7) ? 20 : 0;
        return (Math.Min(stats.Count, 10) * 8) + recent;
    }

    /// <summary>Lower case, accents removed, separators collapsed to single spaces.</summary>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        var space = false;
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(c) || c is '+' or '#')
            {
                if (space && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(char.ToLowerInvariant(c));
                space = false;
            }
            else
            {
                space = true;
            }
        }

        return builder.ToString();
    }

    /// <summary>The name's words, lower case; camel humps split too ("PowerShell" → power, shell).</summary>
    public static List<string> Words(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var words = new List<string>();
        var current = new StringBuilder();
        char previous = ' ';
        foreach (var c in name)
        {
            var hump = char.IsUpper(c) && char.IsLower(previous);
            if (!(char.IsLetterOrDigit(c) || c is '+' or '#') || hump)
            {
                Flush();
            }

            if (char.IsLetterOrDigit(c) || c is '+' or '#')
            {
                current.Append(c);
            }

            previous = c;
        }

        Flush();
        return words;

        void Flush()
        {
            if (current.Length > 0)
            {
                words.Add(Normalize(current.ToString()));
                current.Clear();
            }
        }
    }

    private static bool InOrder(string[] parts, List<string> words)
    {
        var w = 0;
        foreach (var part in parts)
        {
            while (w < words.Count && !words[w].StartsWith(part, StringComparison.Ordinal))
            {
                w++;
            }

            if (w == words.Count)
            {
                return false;
            }

            w++;
        }

        return true;
    }

    // Every query letter in order; letters that start a word count more, long gaps less.
    private static double? Scattered(string q, string n, List<string> words)
    {
        var starts = new HashSet<int>();
        var at = 0;
        foreach (var word in words)
        {
            var index = n.IndexOf(word, at, StringComparison.Ordinal);
            if (index >= 0)
            {
                starts.Add(index);
                at = index + word.Length;
            }
        }

        var position = 0;
        var atStarts = 0;
        var gaps = 0;
        var last = -1;
        foreach (var c in q)
        {
            var found = n.IndexOf(c, position);
            if (found < 0)
            {
                return null;
            }

            if (starts.Contains(found))
            {
                atStarts++;
            }

            if (last >= 0)
            {
                gaps += found - last - 1;
            }

            last = found;
            position = found + 1;
        }

        return 100 + (200.0 * atStarts / q.Length) - Math.Min(gaps * 3, 90);
    }
}
