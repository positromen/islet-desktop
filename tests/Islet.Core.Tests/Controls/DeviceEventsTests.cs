using Islet.Core.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Controls;

public sealed class DeviceEventsTests
{
    [Fact]
    public void One_drive_with_several_windows_events_gives_one_alert_each_way()
    {
        var time = new FakeTimeProvider();
        var gate = new DeviceAlertGate(time);
        gate.Allow("SanDisk Ultra", added: true).ShouldBeTrue();
        time.Advance(TimeSpan.FromMilliseconds(200));
        gate.Allow("SanDisk Ultra ", added: true).ShouldBeFalse();
        time.Advance(TimeSpan.FromMilliseconds(300));
        gate.Allow("SanDisk Ultra", added: true).ShouldBeFalse();

        time.Advance(TimeSpan.FromSeconds(5));
        gate.Allow("SanDisk Ultra", added: false).ShouldBeTrue();
        gate.Allow("SanDisk Ultra", added: false).ShouldBeFalse();
    }

    [Fact]
    public void Different_drives_and_a_later_replug_alert_again()
    {
        var time = new FakeTimeProvider();
        var gate = new DeviceAlertGate(time);
        gate.Allow("Drive A", true).ShouldBeTrue();
        gate.Allow("Drive B", true).ShouldBeTrue();
        time.Advance(TimeSpan.FromSeconds(2));
        gate.Allow("Drive A", true).ShouldBeTrue();
    }

    [Fact]
    public void Titles_read_naturally() =>
        (DeviceAlertGate.Title(" SanDisk Ultra ", true), DeviceAlertGate.Title("SanDisk Ultra", false)).ShouldBe(("SanDisk Ultra connected", "SanDisk Ultra removed"));
}
