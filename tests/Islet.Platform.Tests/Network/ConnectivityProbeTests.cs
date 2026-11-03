using Islet.Core.Controls;
using Islet.Platform.Network;
using Islet.Platform.Radios;

namespace Islet.Platform.Tests.Network;

/// <summary>Reads (never switches) the real connection and radios; results go to the test log.</summary>
public class ConnectivityProbeTests
{
    [Fact]
    public void Connection_reads()
    {
        var state = NetworkStatus.Current();
        TestContext.Current.SendDiagnosticMessage($"network: {Connectivity.Describe(state)}; bars {state.SignalBars}");
        Enum.IsDefined(state.Level).ShouldBeTrue();
    }

    [Fact]
    public async Task Radios_read_with_a_reason_when_they_cant_be_switched()
    {
        foreach (var radio in await RadioSwitches.ReadAsync())
        {
            TestContext.Current.SendDiagnosticMessage($"{radio.Kind}: present {radio.Present}, on {radio.On}, toggle {radio.CanToggle} {radio.Reason}");
            (radio.CanToggle || radio.Reason is not null).ShouldBeTrue();
        }
    }
}
