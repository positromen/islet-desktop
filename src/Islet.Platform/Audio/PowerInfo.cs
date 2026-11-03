using System.Runtime.InteropServices;
using Windows.System.Power;

namespace Islet.Platform.Audio;

/// <summary>Battery saver state (MUS-19: the visualizer is always off in battery-saving mode).</summary>
public static class PowerInfo
{
    public static bool EnergySaverOn
    {
        get
        {
            try
            {
                return PowerManager.EnergySaverStatus == EnergySaverStatus.On;
            }
            catch (COMException)
            {
                return false;
            }
        }
    }

    /// <summary>Raised on a WinRT thread when battery saver turns on or off.</summary>
    public static event EventHandler? EnergySaverChanged
    {
        add => PowerManager.EnergySaverStatusChanged += (_, _) => value?.Invoke(null, EventArgs.Empty);
        remove { /* PowerManager keeps the handler for the process lifetime; Islet subscribes once. */ }
    }
}
