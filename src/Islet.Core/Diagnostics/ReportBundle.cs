using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Islet.Core.Diagnostics;

/// <summary>
/// PLT-11: an error report the owner can attach to an issue: the diagnostics summary, the newest
/// logs and crash reports, every file run through the <see cref="Redactor"/>. Written locally;
/// Islet never sends it anywhere.
/// </summary>
public static class ReportBundle
{
    public const int Logs = 3;

    public const int CrashReports = 5;

    /// <summary>Largest slice of one log kept (its end, where the error is).</summary>
    public const int MaxLogChars = 512 * 1024;

    public static string Export(IsletPaths paths, Redactor redactor, string summary, string folder, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(redactor);
        ArgumentNullException.ThrowIfNull(summary);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"islet-report-{now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.zip");
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        Add(zip, "summary.txt", redactor.Redact(summary));
        foreach (var log in Newest(paths.Logs, "*.log", Logs))
        {
            Add(zip, $"logs/{Path.GetFileName(log)}", redactor.Redact(Tail(log)));
        }

        foreach (var crash in Newest(paths.Crash, "*", CrashReports))
        {
            Add(zip, $"crash/{Path.GetFileName(crash)}", redactor.Redact(Tail(crash)));
        }

        return file;
    }

    private static IEnumerable<string> Newest(string folder, string pattern, int count) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, pattern).OrderByDescending(File.GetLastWriteTimeUtc).Take(count)
            : [];

    // Logs are open for writing; share the handle rather than fail.
    private static string Tail(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = reader.ReadToEnd();
        return text.Length <= MaxLogChars ? text : "[earlier lines left out]\n" + text[^MaxLogChars..];
    }

    private static void Add(ZipArchive zip, string name, string text)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
        writer.Write(text);
    }
}
