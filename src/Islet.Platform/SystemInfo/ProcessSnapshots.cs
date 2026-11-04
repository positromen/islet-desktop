using System.ComponentModel;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.Graphics.Dwm;
using global::Windows.Win32.UI.WindowsAndMessaging;
using Islet.Core.SystemStatus;

namespace Islet.Platform.SystemInfo;

/// <summary>
/// SYS-06/07: process snapshots (CPU time and private bytes) and the apps that have a window in
/// Alt+Tab. Protected processes that refuse to share their times are skipped. Reads only; takes
/// tens of milliseconds, so callers run it off the UI thread and only while the list is shown.
/// </summary>
public static class ProcessSnapshots
{
    public static IReadOnlyList<ProcessReading> Take()
    {
        var result = new List<ProcessReading>();
        foreach (var process in System.Diagnostics.Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    // No exe path here: reading every process's modules is slow; the top rows look theirs up (ExePathFor).
                    result.Add(new ProcessReading(process.Id, process.ProcessName, process.TotalProcessorTime, process.PrivateMemorySize64, null));
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // Access denied (protected or elevated) or it just exited.
                }
            }
        }

        return result;
    }

    /// <summary>Windows Alt+Tab shows: visible, top-level, not owned, not a tool window, not cloaked, with a title.</summary>
    public static unsafe IReadOnlyList<RunningApp> Apps()
    {
        var windowsByProcess = new Dictionary<uint, int>();
        PInvoke.EnumWindows((HWND hwnd, LPARAM lParam) =>
        {
            if (IsAltTabWindow(hwnd))
            {
                uint pid = 0;
                _ = PInvoke.GetWindowThreadProcessId(hwnd, &pid);
                windowsByProcess[pid] = windowsByProcess.GetValueOrDefault(pid) + 1;
            }

            return true;
        }, default);

        var apps = new Dictionary<string, RunningApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var (pid, count) in windowsByProcess)
        {
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById((int)pid);
                var name = process.ProcessName;
                apps[name] = apps.TryGetValue(name, out var existing)
                    ? existing with { Windows = existing.Windows + count }
                    : new RunningApp(name, count, ExePath(process));
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                // Exited since the enumeration.
            }
        }

        return [.. apps.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static unsafe bool IsAltTabWindow(HWND hwnd)
    {
        if (!PInvoke.IsWindowVisible(hwnd) || PInvoke.GetWindow(hwnd, GET_WINDOW_CMD.GW_OWNER) != HWND.Null || PInvoke.GetWindowTextLength(hwnd) == 0)
        {
            return false;
        }

        var exStyle = (WINDOW_EX_STYLE)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        if (exStyle.HasFlag(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW))
        {
            return false;
        }

        // Suspended Store apps and windows on other virtual desktops are "cloaked".
        int cloaked = 0;
        return PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(int)).Failed || cloaked == 0;
    }

    /// <summary>The exe of a running process (for its icon), or null when Windows won't say.</summary>
    public static string? ExePathFor(string processName)
    {
        foreach (var process in System.Diagnostics.Process.GetProcessesByName(processName))
        {
            using (process)
            {
                if (ExePath(process) is { } path)
                {
                    return path;
                }
            }
        }

        return null;
    }

    private static string? ExePath(System.Diagnostics.Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
