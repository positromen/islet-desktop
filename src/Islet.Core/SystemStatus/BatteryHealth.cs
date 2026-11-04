namespace Islet.Core.SystemStatus;

/// <summary>
/// SYS-12/14: battery wear and power draw. Capacities in mWh; ChargeRate in mW (negative while
/// discharging). Cycle count only when the firmware reports one (0 means "not reported").
/// </summary>
public sealed record BatteryHealth(int DesignCapacity, int FullChargeCapacity, int? ChargeRate, int? CycleCount)
{
    /// <summary>Full-charge capacity as a share of the design capacity, capped at 100.</summary>
    public double? HealthPercent => DesignCapacity <= 0 || FullChargeCapacity <= 0 ? null : Math.Min(100, 100.0 * FullChargeCapacity / DesignCapacity);

    /// <summary>"Using 12.4 W", "Charging at 45 W", or null when idle or unknown.</summary>
    public string? PowerText => ChargeRate switch
    {
        null or 0 => null,
        < 0 => $"Using {-ChargeRate.Value / 1000.0:0.0} W",
        _ => $"Charging at {ChargeRate.Value / 1000.0:0.0} W",
    };
}
