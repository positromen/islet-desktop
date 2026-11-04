namespace Islet.Core.SystemStatus;

/// <summary>Where the optional Sensor Helper is.</summary>
public enum SensorHelperPhase
{
    Off,
    Starting,
    Running,
    Cancelled,
    Missing,
    Stopped,
}

/// <summary>
/// SYS-10: what Islet says about CPU temperature. Without the helper it explains how to enable
/// it (install PawnIO, then start the helper through UAC); never "turn off Defender".
/// </summary>
public static class SensorHelperText
{
    public const string PawnIoCommand = "winget install namazso.PawnIO";

    /// <summary>"Fans: CPU Fan 3200 rpm, Fan #2 2900 rpm", or why there are none.</summary>
    public static string FansText(IReadOnlyList<FanReading> fans) => fans.Count == 0
        ? "No fan speeds: this PC's fans aren't visible to the helper (common on laptops, where the embedded controller owns them)."
        : "Fans: " + string.Join(", ", fans.Select(f => $"{f.Name} {f.Rpm} rpm")) + ".";

    public static (string Title, string Detail) Describe(SensorHelperPhase phase, SensorReport? report) => phase switch
    {
        SensorHelperPhase.Running when report?.CpuCelsius is { } c => (
            $"CPU {c:0}°C" + (report.CpuPackageWatts is { } w ? $" · {w:0.#} W" : string.Empty),
            "The Sensor Helper is running. It stops when Islet closes. " + FansText(report.Fans)),
        SensorHelperPhase.Running when report?.Problem == SensorProtocol.ProblemPawnIo => (
            "Install PawnIO to read the CPU temperature",
            $"The helper runs, but the PawnIO driver isn't installed. Run \"{PawnIoCommand}\" yourself (it is a signed driver), then start the helper again."),
        SensorHelperPhase.Running when report?.Problem == SensorProtocol.ProblemNotElevated => (
            "The helper needs permission",
            "It runs without administrator rights, so it can't read the CPU sensors. Start it again and choose Yes when Windows asks."),
        SensorHelperPhase.Running when report is not null => (
            "No CPU temperature sensor found",
            "The helper runs, but this CPU reports no temperature it can read."),
        SensorHelperPhase.Running or SensorHelperPhase.Starting => ("Starting the Sensor Helper…", "Windows asks for permission first."),
        SensorHelperPhase.Cancelled => ("Not started", "Windows asked for permission and it was declined. Nothing was changed."),
        SensorHelperPhase.Missing => ("Sensor Helper not found", "Islet.SensorHelper.exe isn't installed next to Islet."),
        SensorHelperPhase.Stopped => ("The Sensor Helper stopped", "Start it again to read the CPU temperature."),
        _ => (
            "Enable Sensor Helper",
            $"CPU temperature needs two steps: 1. install the signed PawnIO driver yourself (\"{PawnIoCommand}\"); 2. start the helper here and choose Yes when Windows asks. It runs only while Islet does."),
    };
}
