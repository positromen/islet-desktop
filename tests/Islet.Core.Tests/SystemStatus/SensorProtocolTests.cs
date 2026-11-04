using Islet.Core.SystemStatus;

namespace Islet.Core.Tests.SystemStatus;

public sealed class SensorProtocolTests
{
    private const string Token = "secret-token";

    [Fact]
    public void A_report_round_trips()
    {
        var line = SensorProtocol.Write(new SensorReport(Token, 54.5, 12.25, null));
        line.ShouldNotContain("\n");
        var report = SensorProtocol.Read(line, Token)!;
        (report.Token, report.CpuCelsius, report.CpuPackageWatts, report.Problem).ShouldBe((Token, (double?)54.5, (double?)12.25, (string?)null));
        report.Fans.ShouldBeEmpty();
    }

    [Fact]
    public void A_wrong_token_is_refused()
    {
        var line = SensorProtocol.Write(new SensorReport("someone-else", 54, null, null));
        SensorProtocol.Read(line, Token).ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"cpuCelsius\": 50}")]
    [InlineData("[1,2,3]")]
    public void Malformed_lines_are_ignored(string line) => SensorProtocol.Read(line, Token).ShouldBeNull();

    [Fact]
    public void An_overlong_line_is_ignored() =>
        SensorProtocol.Read(new string(' ', SensorProtocol.MaxLineChars + 1), Token).ShouldBeNull();

    [Fact]
    public void Impossible_readings_are_dropped()
    {
        var report = SensorProtocol.Read(SensorProtocol.Write(new SensorReport(Token, 900, -5, null)), Token)!;
        report.CpuCelsius.ShouldBeNull();
        report.CpuPackageWatts.ShouldBeNull();
    }

    [Fact]
    public void Fans_come_through_and_impossible_ones_are_dropped()
    {
        var sent = new SensorReport(Token, 50, null, null) { Fans = [new("CPU Fan", 3200), new("Fan #2", 0), new("Bogus", 90000), new(new string('x', 60), 1500)] };
        var fans = SensorProtocol.Read(SensorProtocol.Write(sent), Token)!.Fans;
        fans.Select(f => f.Rpm).ShouldBe([3200, 1500]);
        fans[1].Name.Length.ShouldBe(40);
    }

    [Fact]
    public void A_report_without_fans_reads_as_none() =>
        SensorProtocol.Read($"{{\"token\":\"{Token}\",\"cpuCelsius\":50}}", Token)!.Fans.ShouldBeEmpty();

    [Fact]
    public void A_problem_comes_through() =>
        SensorProtocol.Read(SensorProtocol.Write(new SensorReport(Token, null, null, SensorProtocol.ProblemPawnIo)), Token)!.Problem.ShouldBe("pawnio");
}
