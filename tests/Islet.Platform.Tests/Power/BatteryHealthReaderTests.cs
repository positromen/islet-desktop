using Islet.Platform.Power;

namespace Islet.Platform.Tests.Power;

public class BatteryHealthReaderTests
{
    [Fact]
    public void A_laptop_reports_its_capacities()
    {
        if (BatteryHealthReader.Read() is not { } health)
        {
            Assert.Skip("No battery.");
            return;
        }

        health.DesignCapacity.ShouldBeGreaterThan(0);
        health.FullChargeCapacity.ShouldBeGreaterThan(0);
        health.HealthPercent.ShouldNotBeNull().ShouldBeInRange(1, 100);
    }
}
