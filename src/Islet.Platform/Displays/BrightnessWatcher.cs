using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Islet.Platform.Displays;

/// <summary>
/// CTL-15: the built-in panel's brightness changes (keys, Windows, Islet) through the WMI event
/// WmiMonitorBrightnessEvent, so Islet can show its own OSD. Windows' native brightness OSD is
/// drawn by the shell and can't be suppressed from a standard-user app (FEASIBILITY.md).
/// </summary>
public sealed class BrightnessWatcher(ILogger<BrightnessWatcher> logger) : IDisposable
{
    private ManagementEventWatcher? _watcher;

    /// <summary>Raised on a WMI thread with the new level (0–100).</summary>
    public event EventHandler<int>? Changed;

    public void Start()
    {
        if (_watcher is not null)
        {
            return;
        }

        try
        {
            _watcher = new ManagementEventWatcher(new ManagementScope(@"root\WMI"), new EventQuery("SELECT * FROM WmiMonitorBrightnessEvent"));
            _watcher.EventArrived += OnEvent;
            _watcher.Start();
            logger.LogInformation("Brightness watcher started");
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
            // Desktops without a built-in panel don't have the event class.
            logger.LogInformation("No built-in brightness events ({Message})", ex.Message);
            _watcher?.Dispose();
            _watcher = null;
        }
    }

    public void Dispose()
    {
        if (_watcher is null)
        {
            return;
        }

        _watcher.EventArrived -= OnEvent;
        try
        {
            _watcher.Stop();
        }
        catch (ManagementException ex)
        {
            logger.LogDebug(ex, "Stopping the brightness watcher failed");
        }

        _watcher.Dispose();
        _watcher = null;
    }

    private void OnEvent(object sender, EventArrivedEventArgs e)
    {
        if (e.NewEvent["Brightness"] is { } value)
        {
            Changed?.Invoke(this, Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
