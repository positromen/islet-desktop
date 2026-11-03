using System.Runtime.InteropServices;
using global::Windows.Win32;
using Islet.Core.Pet;
using Windows.System.Power;

namespace Islet.Platform.Audio;

/// <summary>
/// PET-14/15: battery level and charging (PowerManager), and whole-system CPU use from
/// GetSystemTimes deltas. Readings only; callers decide how often to ask.
/// </summary>
public sealed class SystemLoad
{
    private ulong _idle;
    private ulong _total;

    /// <summary>The battery now, or null on a desktop without one.</summary>
    public static BatteryReading? Battery()
    {
        try
        {
            if (PowerManager.BatteryStatus == BatteryStatus.NotPresent)
            {
                return null;
            }

            var charging = PowerManager.BatteryStatus == BatteryStatus.Charging
                || (PowerManager.PowerSupplyStatus != PowerSupplyStatus.NotPresent && PowerManager.RemainingChargePercent >= 100);
            return new BatteryReading(PowerManager.RemainingChargePercent, charging);
        }
        catch (COMException)
        {
            return null;
        }
    }

    /// <summary>Raised on a WinRT thread when the charge or the charging state changes.</summary>
    public static event EventHandler? BatteryChanged
    {
        add
        {
            PowerManager.RemainingChargePercentChanged += (_, _) => value?.Invoke(null, EventArgs.Empty);
            PowerManager.BatteryStatusChanged += (_, _) => value?.Invoke(null, EventArgs.Empty);
        }

        remove { /* PowerManager keeps the handler for the process lifetime; Islet subscribes once. */ }
    }

    /// <summary>CPU use (0–100) since the previous call; the first call returns 0.</summary>
    public double CpuPercent()
    {
        if (!PInvoke.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return 0;
        }

        var idleNow = Ticks(idle);
        var totalNow = Ticks(kernel) + Ticks(user); // kernel time includes idle time
        var idleDelta = idleNow - _idle;
        var totalDelta = totalNow - _total;
        var first = _total == 0;
        (_idle, _total) = (idleNow, totalNow);
        return first || totalDelta == 0 ? 0 : Math.Clamp(100.0 * (totalDelta - idleDelta) / totalDelta, 0, 100);
    }

    private static ulong Ticks(System.Runtime.InteropServices.ComTypes.FILETIME t) => ((ulong)(uint)t.dwHighDateTime << 32) | (uint)t.dwLowDateTime;
}
