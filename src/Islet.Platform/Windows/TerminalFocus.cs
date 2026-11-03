using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.WindowsAndMessaging;
using Islet.Core.Ipc;

namespace Islet.Platform.Windows;

/// <summary>
/// AGT-15 / AGT-16: bring the terminal (Windows Terminal, conhost) or editor (VS Code, Cursor) that
/// runs an agent session to the front. Walks the hook's ancestor chain nearest-first and picks the
/// first process with a visible top-level window, skipping any PID whose start time no longer
/// matches (the PID was reused). Call it while handling the owner's click.
/// </summary>
public static class TerminalFocus
{
    public static string? Focus(IReadOnlyList<AncestorProcess> ancestry)
    {
        ArgumentNullException.ThrowIfNull(ancestry);
        foreach (var ancestor in ancestry)
        {
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById(ancestor.Pid);
                if (ancestor.StartTicks != 0 && process.StartTime.ToUniversalTime().Ticks != ancestor.StartTicks)
                {
                    continue; // Not the same process any more.
                }

                var hwnd = new HWND(process.MainWindowHandle);
                if (hwnd == HWND.Null || !PInvoke.IsWindowVisible(hwnd))
                {
                    continue;
                }

                if (PInvoke.IsIconic(hwnd))
                {
                    PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_RESTORE);
                }

                PInvoke.SetForegroundWindow(hwnd);
                return ancestor.Name;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Gone or inaccessible; try the next ancestor.
            }
        }

        return null;
    }
}
