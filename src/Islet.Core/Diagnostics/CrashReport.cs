using System.Globalization;
using System.Text;

namespace Islet.Core.Diagnostics;

public sealed record CrashInfo(
    string Source,
    Exception Exception,
    string AppVersion,
    string OsVersion,
    TimeSpan Uptime,
    bool SafeMode,
    IReadOnlyList<string> RecentLog);

public static class CrashReport
{
    public const int KeepFiles = 20;

    /// <summary>Writes crash\crash-*.txt and prunes old reports. Returns the file path.</summary>
    public static string Write(IsletPaths paths, CrashInfo info, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(time);

        Directory.CreateDirectory(paths.Crash);
        var now = time.GetUtcNow();
        var file = Path.Combine(paths.Crash, $"crash-{now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)}.txt");
        File.WriteAllText(file, Format(info, now), Encoding.UTF8);
        Prune(paths.Crash);
        return file;
    }

    public static string Format(CrashInfo info, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(info);
        var text = new StringBuilder();
        var c = CultureInfo.InvariantCulture;
        text.AppendLine(c, $"{Branding.AppName} crash report");
        text.AppendLine(c, $"Time (UTC): {now:O}");
        text.AppendLine(c, $"Version: {info.AppVersion}");
        text.AppendLine(c, $"OS: {info.OsVersion}");
        text.AppendLine(c, $"Uptime: {info.Uptime:hh\\:mm\\:ss}");
        text.AppendLine(c, $"Safe mode: {info.SafeMode}");
        text.AppendLine(c, $"Source: {info.Source}");
        text.AppendLine();
        text.AppendLine("Exception");
        text.AppendLine(info.Exception.ToString());
        text.AppendLine();
        text.AppendLine(c, $"Last {info.RecentLog.Count} log lines");
        foreach (var line in info.RecentLog)
        {
            text.AppendLine(line);
        }

        return text.ToString();
    }

    private static void Prune(string folder)
    {
        var old = new DirectoryInfo(folder).GetFiles("crash-*.txt")
            .OrderByDescending(f => f.Name, StringComparer.Ordinal)
            .Skip(KeepFiles);
        foreach (var file in old)
        {
            file.Delete();
        }
    }
}
