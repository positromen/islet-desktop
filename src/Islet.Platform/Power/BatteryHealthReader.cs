using System.Management;
using System.Runtime.InteropServices;
using Islet.Core.SystemStatus;
using Windows.Devices.Power;

namespace Islet.Platform.Power;

/// <summary>
/// SYS-12/14: capacities and charge rate from the aggregate battery report (WinRT, no admin;
/// WMI's BatteryStaticData needs admin), the cycle count from WMI BatteryCycleCount when the
/// firmware fills it in. Null on desktops.
/// </summary>
public static class BatteryHealthReader
{
    public static BatteryHealth? Read()
    {
        try
        {
            var report = Battery.AggregateBattery.GetReport();
            if (report.DesignCapacityInMilliwattHours is not { } design || report.FullChargeCapacityInMilliwattHours is not { } full)
            {
                return null;
            }

            return new BatteryHealth(design, full, report.ChargeRateInMilliwatts, CycleCount());
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static int? CycleCount()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CycleCount FROM BatteryCycleCount");
            foreach (var item in searcher.Get())
            {
                using (item)
                {
                    var cycles = Convert.ToInt32(item["CycleCount"], System.Globalization.CultureInfo.InvariantCulture);
                    return cycles > 0 ? cycles : null;
                }
            }
        }
        catch (ManagementException)
        {
        }
        catch (COMException)
        {
        }

        return null;
    }
}
