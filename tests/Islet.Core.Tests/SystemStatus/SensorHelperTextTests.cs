using Islet.Core.SystemStatus;

namespace Islet.Core.Tests.SystemStatus;

public sealed class SensorHelperTextTests
{
    private static SensorReport Report(double? celsius, double? watts = null, string? problem = null) => new("t", celsius, watts, problem);

    [Fact]
    public void Without_the_helper_it_explains_both_steps_and_never_mentions_defender()
    {
        var (title, detail) = SensorHelperText.Describe(SensorHelperPhase.Off, null);
        title.ShouldBe("Enable Sensor Helper");
        detail.ShouldContain(SensorHelperText.PawnIoCommand);
        detail.ShouldContain("Windows asks");
        detail.ShouldNotContain("Defender", Case.Insensitive);
    }

    [Fact]
    public void A_reading_shows_temperature_and_power() =>
        SensorHelperText.Describe(SensorHelperPhase.Running, Report(54.4, 12.24)).Title.ShouldBe("CPU 54°C · 12.2 W");

    [Fact]
    public void A_reading_without_power_shows_just_the_temperature() =>
        SensorHelperText.Describe(SensorHelperPhase.Running, Report(61)).Title.ShouldBe("CPU 61°C");

    [Theory]
    [InlineData(SensorProtocol.ProblemPawnIo, "Install PawnIO to read the CPU temperature")]
    [InlineData(SensorProtocol.ProblemNotElevated, "The helper needs permission")]
    [InlineData(SensorProtocol.ProblemNoSensor, "No CPU temperature sensor found")]
    public void Each_problem_says_what_to_do(string problem, string title) =>
        SensorHelperText.Describe(SensorHelperPhase.Running, Report(null, problem: problem)).Title.ShouldBe(title);

    [Fact]
    public void Fans_are_listed_or_explained()
    {
        SensorHelperText.FansText([new("CPU Fan", 3200), new("GPU Fan", 2900)]).ShouldBe("Fans: CPU Fan 3200 rpm, GPU Fan 2900 rpm.");
        SensorHelperText.FansText([]).ShouldContain("embedded controller");
    }

    [Fact]
    public void A_declined_prompt_changes_nothing() =>
        SensorHelperText.Describe(SensorHelperPhase.Cancelled, null).Detail.ShouldContain("Nothing was changed");
}
