using System.ComponentModel;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.Platform.Media;

/// <summary>
/// MUS-16: bring the app behind a media session to the front, from its AppUserModelID.
/// Desktop apps: their process's main window. Packaged apps: activated through the shell.
/// Must be called while handling the owner's click (foreground-lock rules).
/// </summary>
public static class AppActivator
{
    private static readonly Dictionary<string, string> ProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["308046B0AF4A39CB"] = "firefox",
        ["F0DC299D809B9700"] = "zen",
    };

    public static bool Activate(string appUserModelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appUserModelId);
        if (appUserModelId.Contains('!', StringComparison.Ordinal))
        {
            // Packaged app (Apple Music, Spotify Store): the shell activates its existing window.
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{appUserModelId}") { UseShellExecute = false })?.Dispose();
                return true;
            }
            catch (Win32Exception)
            {
                return false;
            }
        }

        var name = ProcessNames.GetValueOrDefault(appUserModelId)
            ?? (appUserModelId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? appUserModelId[..^4] : appUserModelId);
        foreach (var process in System.Diagnostics.Process.GetProcessesByName(name))
        {
            using (process)
            {
                var hwnd = new HWND(process.MainWindowHandle);
                if (hwnd == HWND.Null)
                {
                    continue;
                }

                if (PInvoke.IsIconic(hwnd))
                {
                    PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_RESTORE);
                }

                return PInvoke.SetForegroundWindow(hwnd);
            }
        }

        return false;
    }
}
