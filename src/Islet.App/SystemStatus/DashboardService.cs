using System.Windows;
using Islet.Core.SystemStatus;
using Microsoft.Extensions.Logging;

namespace Islet.App.SystemStatus;

/// <summary>
/// SYS-15: opens the dashboard on demand and lets it go when closed, so nothing of it stays in
/// memory. Opening it again while it's up just brings it forward.
/// </summary>
public sealed class DashboardService(SystemHistory history, HistoryRecorder recorder, TimeProvider time, ILogger<DashboardService> logger)
{
    private DashboardWindow? _window;

    public bool IsOpen => _window is not null;

    /// <summary>The open window, if any (the developer memory check holds it weakly).</summary>
    public DashboardWindow? Window => _window;

    public void Open()
    {
        if (_window is { } open)
        {
            if (open.WindowState == WindowState.Minimized)
            {
                open.WindowState = WindowState.Normal;
            }

            open.Activate();
            return;
        }

        _window = new DashboardWindow(history, recorder, time, logger);
        _window.Closed += (_, _) =>
        {
            _window = null;
            logger.LogDebug("Dashboard closed");
        };
        _window.Show();
        _window.Activate();
        logger.LogDebug("Dashboard opened");
    }

    public void Close() => _window?.Close();
}
