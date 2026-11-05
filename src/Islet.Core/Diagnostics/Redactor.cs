using System.Text.RegularExpressions;

namespace Islet.Core.Diagnostics;

/// <summary>
/// Strips personal details from text the owner might share (PLT-07 "Copy redacted report",
/// PLT-11 error report export): the profile path, user and machine names, email addresses,
/// IP addresses and anything that looks like a key or token.
/// </summary>
public sealed partial class Redactor(string userName, string userProfile, string machineName)
{
    public static Redactor ForCurrentUser() => new(
        Environment.UserName,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.MachineName);

    public string Redact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (!string.IsNullOrEmpty(userProfile))
        {
            text = Regex.Replace(text, Regex.Escape(userProfile), "%USERPROFILE%", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        // Folder names elsewhere (a source tree, a second drive) can hold a real name; keep only the file name.
        text = DrivePathPattern().Replace(text, "<path>\\");
        text = UncPathPattern().Replace(text, "<path>\\");

        // Tokens first: a bearer value or a key can contain things that look like other patterns.
        text = BearerPattern().Replace(text, "${scheme} <token>");
        text = KeyValuePattern().Replace(text, "${name}${sep}<token>");
        text = KnownKeyPattern().Replace(text, "<token>");
        text = JwtPattern().Replace(text, "<token>");
        text = LongSecretPattern().Replace(text, "<token>");
        text = EmailPattern().Replace(text, "<email>");
        text = Ipv4Pattern().Replace(text, m => m.Value is "127.0.0.1" or "0.0.0.0" ? m.Value : "<ip>");
        text = Ipv6Pattern().Replace(text, "<ip>");
        text = ReplaceWord(text, machineName, "<machine>");
        text = ReplaceWord(text, userName, "<user>");
        return text;
    }

    private static string ReplaceWord(string text, string word, string replacement)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Length < 2)
        {
            return text;
        }

        return Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(word)}(?![\p{{L}}\p{{N}}])", replacement, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    [GeneratedRegex(@"\b[A-Za-z]:\\(?:[^\\/:*?""<>|\r\n]+\\)+", RegexOptions.CultureInvariant)]
    private static partial Regex DrivePathPattern();

    [GeneratedRegex(@"\\\\[^\\\s]+\\(?:[^\\/:*?""<>|\r\n]+\\)*", RegexOptions.CultureInvariant)]
    private static partial Regex UncPathPattern();

    [GeneratedRegex(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"(?<scheme>Bearer|Basic|token)\s+[A-Za-z0-9._~+/=-]{8,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerPattern();

    // key=..., token: "...", password=..., ?sig=... in URLs and logs.
    [GeneratedRegex(@"(?<name>\b(?:api[_-]?key|access[_-]?token|refresh[_-]?token|token|secret|password|passwd|pwd|sig|signature|auth|key)\b)(?<sep>[""']?\s*[:=]\s*[""']?)[^\s""'&,;]{4,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyValuePattern();

    [GeneratedRegex(@"\b(?:sk-(?:ant-)?[A-Za-z0-9_-]{16,}|gh[pousr]_[A-Za-z0-9]{20,}|xox[abprs]-[A-Za-z0-9-]{10,}|AIza[0-9A-Za-z_-]{30,})", RegexOptions.CultureInvariant)]
    private static partial Regex KnownKeyPattern();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}", RegexOptions.CultureInvariant)]
    private static partial Regex JwtPattern();

    // 32+ characters of hex or base64-ish with at least one digit: keys, hashes of secrets, session ids.
    [GeneratedRegex(@"(?<![A-Za-z0-9+/_-])(?=[A-Za-z0-9+/_-]*\d)(?=[A-Za-z0-9+/_-]*[A-Za-z])[A-Za-z0-9+/_-]{32,}={0,2}(?![A-Za-z0-9+/_-])", RegexOptions.CultureInvariant)]
    private static partial Regex LongSecretPattern();

    [GeneratedRegex(@"\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Ipv4Pattern();

    // Needs a hex letter or "::", so clock times such as 21:57:54 are left alone.
    [GeneratedRegex(@"(?<![0-9A-Fa-f:])(?=[0-9A-Fa-f:]*(?:[A-Fa-f]|::))(?:[0-9A-Fa-f]{0,4}:){2,7}[0-9A-Fa-f]{1,4}(?![0-9A-Fa-f:])", RegexOptions.CultureInvariant)]
    private static partial Regex Ipv6Pattern();
}
