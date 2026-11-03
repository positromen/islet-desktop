using Islet.Core.Activities;
using Islet.Core.Controls;
using Islet.Core.Pet;

namespace Islet.Core.Tests.Controls;

public sealed class BatteryAlertsTests
{
    private static readonly int[] Levels = [20, 10, 5];

    private static List<BatteryAlert?> Run(params BatteryReading[] readings)
    {
        var alerts = new BatteryAlerts();
        return [.. readings.Select(r => alerts.Next(r, Levels))];
    }

    [Fact]
    public void Plugging_in_and_out()
    {
        var a = Run(new(60, false), new(60, true), new(61, false));
        a[0].ShouldBeNull();
        (a[1]!.Kind, a[1]!.Title).ShouldBe((BatteryAlertKind.PluggedIn, "Charging · 60%"));
        (a[2]!.Kind, a[2]!.Title).ShouldBe((BatteryAlertKind.Unplugged, "On battery · 61%"));
    }

    [Fact]
    public void Full_once_while_charging()
    {
        var a = Run(new(98, true), new(99, true), new(100, true), new(100, true));
        a[2]!.Kind.ShouldBe(BatteryAlertKind.Full);
        a[3].ShouldBeNull();
    }

    [Fact]
    public void Each_low_level_once_per_discharge_and_the_last_one_is_urgent()
    {
        var a = Run(new(25, false), new(20, false), new(19, false), new(10, false), new(9, false), new(5, false));
        a[1]!.Title.ShouldBe("Battery low · 20%");
        a[1]!.Priority.ShouldBe(ActivityPriority.Normal);
        a[2].ShouldBeNull();
        a[3]!.Title.ShouldBe("Battery low · 10%");
        a[4].ShouldBeNull();
        (a[5]!.Title, a[5]!.Priority, a[5]!.Glow).ShouldBe(("Battery very low · 5%", ActivityPriority.High, BatteryAlerts.Red));
    }

    [Fact]
    public void A_big_drop_gives_one_alert_and_charging_resets_them()
    {
        var a = Run(new(30, false), new(8, false), new(7, false), new(8, true), new(8, false));
        a[1]!.Title.ShouldBe("Battery low · 8%");
        a[2].ShouldBeNull();
        a[3]!.Kind.ShouldBe(BatteryAlertKind.PluggedIn);
        a[4]!.Kind.ShouldBe(BatteryAlertKind.Low);
    }

    [Fact]
    public void Starting_low_says_so_starting_fine_says_nothing()
    {
        Run(new BatteryReading(15, false))[0]!.Kind.ShouldBe(BatteryAlertKind.Low);
        Run(new BatteryReading(80, false))[0].ShouldBeNull();
        Run(new BatteryReading(15, true))[0].ShouldBeNull();
    }

    [Fact]
    public void Glyphs_follow_the_level()
    {
        BatteryAlerts.Glyph(100, false).ShouldBe("\uE83F");
        BatteryAlerts.Glyph(42, false).ShouldBe("\uE854");
        BatteryAlerts.Glyph(42, true).ShouldBe("\uE83E");
    }
}
