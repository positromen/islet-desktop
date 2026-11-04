using Islet.Core.SystemStatus;

namespace Islet.Core.Tests.SystemStatus;

public sealed class BatteryHealthTests
{
    [Fact]
    public void Health_is_full_over_design_capped_at_100()
    {
        new BatteryHealth(70_000, 64_560, null, null).HealthPercent!.Value.ShouldBe(92.2, 0.1);
        new BatteryHealth(60_000, 62_000, null, null).HealthPercent.ShouldBe(100);
        new BatteryHealth(0, 50_000, null, null).HealthPercent.ShouldBeNull();
    }

    [Fact]
    public void Power_draw_reads_naturally()
    {
        new BatteryHealth(1, 1, -12_400, null).PowerText.ShouldBe("Using 12.4 W");
        new BatteryHealth(1, 1, 45_000, null).PowerText.ShouldBe("Charging at 45.0 W");
        new BatteryHealth(1, 1, 0, null).PowerText.ShouldBeNull();
    }
}
