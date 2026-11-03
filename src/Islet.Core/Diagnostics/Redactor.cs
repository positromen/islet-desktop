using System.Text.RegularExpressions;

namespace Islet.Core.Diagnostics;

/// <summary>Strips personal details from text the owner might share (PLT-07 "Copy redacted report").</summary>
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

        text = EmailPattern().Replace(text, "<email>");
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

    [GeneratedRegex(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();
}
