using System.Text.RegularExpressions;

namespace Islet.Core.Calendar;

/// <summary>A meeting link and the service it belongs to ("Google Meet", "Teams", "Zoom").</summary>
public sealed record JoinLink(Uri Url, string Service);

/// <summary>
/// CAL-04: finds a Meet, Teams or Zoom link in an event's fields. Only https links on the
/// services' own domains count, so a look-alike domain in a description never becomes "Join".
/// </summary>
public static partial class JoinLinks
{
    private static readonly (Regex Pattern, string Service)[] Services =
    [
        (Meet(), "Google Meet"),
        (Teams(), "Teams"),
        (Zoom(), "Zoom"),
    ];

    /// <summary>The first link found, checking the fields in the order given (the URL field first).</summary>
    public static JoinLink? Find(params string?[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        foreach (var field in fields)
        {
            if (string.IsNullOrEmpty(field))
            {
                continue;
            }

            foreach (var (pattern, service) in Services)
            {
                if (pattern.Match(field) is { Success: true } match
                    && Uri.TryCreate(match.Value.TrimEnd('.', ',', ')', '>', '"', '\''), UriKind.Absolute, out var url)
                    && url.Scheme == Uri.UriSchemeHttps)
                {
                    return new JoinLink(url, service);
                }
            }
        }

        return null;
    }

    [GeneratedRegex(@"https://meet\.google\.com/[a-z]{3,4}-[a-z]{4}-[a-z]{3,4}(\?[^\s<>""]*)?", RegexOptions.IgnoreCase)]
    private static partial Regex Meet();

    [GeneratedRegex(@"https://teams\.(microsoft|live)\.com/(l/meetup-join|meet)/[^\s<>""]+", RegexOptions.IgnoreCase)]
    private static partial Regex Teams();

    [GeneratedRegex(@"https://([a-z0-9-]+\.)?zoom\.us/(j|my|w)/[^\s<>""]+", RegexOptions.IgnoreCase)]
    private static partial Regex Zoom();
}
