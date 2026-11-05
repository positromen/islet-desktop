using Islet.Core.Pet;
using Islet.Core.Power;

namespace Islet.Core.Tests.Power;

public sealed class PowerSaverPolicyTests
{
    [Theory]
    [InlineData(19, false, true)]
    [InlineData(20, false, false)]
    [InlineData(5, true, false)]
    [InlineData(80, false, false)]
    public void Auto_turns_on_below_twenty_percent_on_battery_only(int percent, bool charging, bool expected)
    {
        PowerSaverPolicy.Decide(PowerSaverMode.Auto, new BatteryReading(percent, charging), energySaverOn: false).Active.ShouldBe(expected);
    }

    [Fact]
    public void Auto_follows_Windows_Energy_Saver_and_says_why()
    {
        var state = PowerSaverPolicy.Decide(PowerSaverMode.Auto, new BatteryReading(90, Charging: true), energySaverOn: true);
        state.Active.ShouldBeTrue();
        state.Reason.ShouldContain("Energy Saver");
        PowerSaverPolicy.Decide(PowerSaverMode.Auto, new BatteryReading(12, false), false).Reason.ShouldBe("battery at 12%");
    }

    [Fact]
    public void A_desktop_without_a_battery_stays_full_speed_on_auto()
    {
        PowerSaverPolicy.Decide(PowerSaverMode.Auto, battery: null, energySaverOn: false).Active.ShouldBeFalse();
    }

    [Fact]
    public void Always_and_Off_override_the_battery()
    {
        PowerSaverPolicy.Decide(PowerSaverMode.Always, null, false).Active.ShouldBeTrue();
        PowerSaverPolicy.Decide(PowerSaverMode.Off, new BatteryReading(3, false), energySaverOn: true).ShouldBe(PowerSaverState.Inactive);
    }
}
