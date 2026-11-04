using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islet.Core.SystemStatus;

// Shared with Islet.SensorHelper by source link: BCL only, source-generated JSON.

/// <summary>
/// One report from the Sensor Helper (SYS-10, SYS-12). Null readings come with a
/// <see cref="Problem"/> ("pawnio", "not-elevated", "no-sensor") so Islet can say what to do.
/// </summary>
public sealed record SensorReport(string Token, double? CpuCelsius, double? CpuPackageWatts, string? Problem)
{
    /// <summary>Fans the helper can see (motherboard or embedded controller), in RPM. Empty on many laptops.</summary>
    public IReadOnlyList<FanReading> Fans { get; init; } = [];
}

/// <summary>One fan: the sensor's name ("CPU Fan", "Fan #1") and its speed.</summary>
public sealed record FanReading(string Name, int Rpm);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SensorReport))]
public sealed partial class SensorJsonContext : JsonSerializerContext;

/// <summary>
/// SYS-10: how the elevated helper talks to Islet. Islet owns the pipe (CurrentUserOnly) and the
/// helper only connects out and writes one JSON line per report. The elevated side reads nothing
/// from other processes, so there is nothing on it to attack; Islet checks the token it handed
/// the helper at launch.
/// </summary>
public static class SensorProtocol
{
    public const int MaxLineChars = 4096;
    public const string ProblemPawnIo = "pawnio";
    public const string ProblemNotElevated = "not-elevated";
    public const string ProblemNoSensor = "no-sensor";

    /// <summary>How often the helper reports.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(2);

    /// <summary>A report older than this is stale (the helper stopped or hung).</summary>
    public static readonly TimeSpan Stale = TimeSpan.FromSeconds(10);

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static string PipeName => $"Islet-sensors-{WindowsIdentity.GetCurrent().User?.Value ?? "user"}";

    public static string Write(SensorReport report) => JsonSerializer.Serialize(report, SensorJsonContext.Default.SensorReport);

    /// <summary>The report on <paramref name="line"/>, or null if it is malformed, too long or carries the wrong token.</summary>
    public static SensorReport? Read(string? line, string token)
    {
        if (string.IsNullOrWhiteSpace(line) || line.Length > MaxLineChars)
        {
            return null;
        }

        try
        {
            var report = JsonSerializer.Deserialize(line, SensorJsonContext.Default.SensorReport);
            if (report is null || !TokensMatch(report.Token, token))
            {
                return null;
            }

            // Readings outside what a CPU can report are dropped rather than shown.
            return report with
            {
                CpuCelsius = report.CpuCelsius is > 0 and <= 150 ? report.CpuCelsius : null,
                CpuPackageWatts = report.CpuPackageWatts is >= 0 and <= 1000 ? report.CpuPackageWatts : null,
                Fans = [.. (report.Fans ?? []).Where(f => f is { Rpm: > 0 and < 20000 } && !string.IsNullOrWhiteSpace(f.Name)).Take(8)
                    .Select(f => f with { Name = f.Name.Length > 40 ? f.Name[..40] : f.Name })],
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Constant-time comparison so the token can't be guessed byte by byte.</summary>
    public static bool TokensMatch(string? a, string? b) =>
        a is not null && b is not null && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(a), System.Text.Encoding.UTF8.GetBytes(b));
}
