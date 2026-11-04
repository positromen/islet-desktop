using Islet.Platform.SystemInfo;

namespace Islet.Platform.Tests.SystemInfo;

public sealed class GpuTemperatureTests
{
    [Fact]
    public void A_gpu_that_reports_temperature_gives_a_plausible_value_without_loading_a_vendor_dll()
    {
        var reading = GpuTemperature.Read();
        if (reading.State == GpuTemperatureState.NoSensor)
        {
            Assert.Skip("No GPU here reports a temperature.");
        }

        if (reading.State == GpuTemperatureState.Asleep)
        {
            Assert.Skip("The discrete GPU is asleep, so it is not read.");
        }

        reading.Celsius!.Value.ShouldBeInRange(15, 110);
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        self.Modules.Cast<System.Diagnostics.ProcessModule>().Select(m => m.ModuleName).ShouldNotContain("nvml.dll");
    }

    [Fact]
    public void Reading_never_throws_and_a_missing_reading_has_a_reason()
    {
        for (var i = 0; i < 3; i++)
        {
            var reading = GpuTemperature.Read();
            (reading.State == GpuTemperatureState.Reading).ShouldBe(reading.Celsius is not null);
        }
    }
}
