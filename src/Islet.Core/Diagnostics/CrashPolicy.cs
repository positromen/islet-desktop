using System.Globalization;

namespace Islet.Core.Diagnostics;

/// <summary>
/// PLT-09: two crashes in a row, each within 60 s of start, make the next start use safe graphics mode.
/// A run that stays up past the window counts as healthy and clears the state.
/// </summary>
public sealed class CrashPolicy(IsletPaths paths)
{
    public static readonly TimeSpan EarlyWindow = TimeSpan.FromSeconds(60);
    public const int EarlyCrashLimit = 2;

    private string CountFile => Path.Combine(paths.Crash, "early-crash-count.txt");

    private string SafeModeFlag => Path.Combine(paths.Crash, "safe-mode.flag");

    public bool SafeModeRequested => File.Exists(SafeModeFlag);

    public int EarlyCrashCount
    {
        get
        {
            try
            {
                return int.TryParse(File.ReadAllText(CountFile), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
            }
            catch (IOException)
            {
                return 0;
            }
        }
    }

    public void RecordCrash(TimeSpan uptime)
    {
        Directory.CreateDirectory(paths.Crash);
        var count = uptime <= EarlyWindow ? EarlyCrashCount + 1 : 0;
        File.WriteAllText(CountFile, count.ToString(CultureInfo.InvariantCulture));
        if (count >= EarlyCrashLimit)
        {
            File.WriteAllText(SafeModeFlag, "Two early crashes in a row; next start uses safe graphics mode.");
        }
    }

    public void MarkHealthy()
    {
        File.Delete(CountFile);
        File.Delete(SafeModeFlag);
    }
}
