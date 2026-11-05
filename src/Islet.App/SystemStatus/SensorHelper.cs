using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using Islet.Core.SystemStatus;
using Microsoft.Extensions.Logging;

namespace Islet.App.SystemStatus;

/// <summary>
/// SYS-10/12: the optional, opt-in Sensor Helper. On request Islet opens its sensor pipe
/// (CurrentUserOnly), starts Islet.SensorHelper.exe through UAC with a fresh token, and keeps the
/// latest report the helper pushes. Islet never elevates itself, and the helper stops with Islet.
/// </summary>
public sealed class SensorHelper(ILogger<SensorHelper> logger) : IDisposable
{
    public const string ExeName = "Islet.SensorHelper.exe";
    private const int ErrorCancelled = 1223;

    private readonly Lock _gate = new();
    private CancellationTokenSource? _stop;
    private SensorReport? _report;
    private DateTimeOffset _reportAt;

    /// <summary>Raised on a pool thread when the phase or the report changes.</summary>
    public event EventHandler? Changed;

    public SensorHelperPhase Phase { get; private set; }

    /// <summary>The latest report, or null once it is stale.</summary>
    public SensorReport? Report
    {
        get
        {
            lock (_gate)
            {
                return _report is not null && DateTimeOffset.UtcNow - _reportAt < SensorProtocol.Stale ? _report : null;
            }
        }
    }

    /// <summary>
    /// False while starting or while it reports a temperature. A running helper that reports a
    /// problem (no PawnIO yet, no elevation) can be started again once that's fixed.
    /// </summary>
    public bool CanStart => Phase != SensorHelperPhase.Starting && !(Phase == SensorHelperPhase.Running && Report?.CpuCelsius is not null);

    /// <summary>Starts the helper; <paramref name="elevate"/> false is for developer checks of the pipe only.</summary>
    public void Start(bool elevate = true)
    {
        if (!CanStart)
        {
            return;
        }

        // A previous helper exits once its pipe closes.
        _stop?.Cancel();

        if (Locate() is not { } exe)
        {
            SetPhase(SensorHelperPhase.Missing);
            logger.LogWarning("{Exe} not found next to Islet", ExeName);
            return;
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _stop?.Dispose();
        _stop = new CancellationTokenSource();
        SetPhase(SensorHelperPhase.Starting);
        _ = Task.Run(() => ListenAsync(token, _stop.Token));
        try
        {
            using var process = Process.Start(new ProcessStartInfo(exe)
            {
                Arguments = $"--parent {Environment.ProcessId} --token {token}",
                UseShellExecute = true,
                Verb = elevate ? "runas" : string.Empty,
            });
            logger.LogInformation("Sensor Helper started ({Mode})", elevate ? "elevated" : "not elevated");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            _stop.Cancel();
            SetPhase(SensorHelperPhase.Cancelled);
            logger.LogInformation("Sensor Helper not started: UAC was declined");
        }
        catch (Win32Exception ex)
        {
            _stop.Cancel();
            SetPhase(SensorHelperPhase.Stopped);
            logger.LogWarning(ex, "Sensor Helper failed to start");
        }
    }

    public void Dispose()
    {
        _stop?.Cancel();
        _stop?.Dispose();
    }

    private static string? Locate()
    {
        // The installed app: the helper shares Islet's folder and its .NET runtime (scripts/package.ps1).
        foreach (var beside in new[] { Path.Combine(AppContext.BaseDirectory, ExeName), Path.Combine(AppContext.BaseDirectory, "SensorHelper", ExeName) })
        {
            if (File.Exists(beside))
            {
                return beside;
            }
        }

        // Developer builds: the helper project's own output.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Islet.sln")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            return null;
        }

        foreach (var configuration in new[] { "Release", "Debug" })
        {
            var dev = Path.Combine(dir.FullName, "src", "Islet.SensorHelper", "bin", configuration, "net10.0-windows", ExeName);
            if (File.Exists(dev))
            {
                return dev;
            }
        }

        return null;
    }

    private async Task ListenAsync(string token, CancellationToken cancellationToken)
    {
        try
        {
            await using var server = new NamedPipeServerStream(SensorProtocol.PipeName, PipeDirection.In, 2, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectTimeout.CancelAfter(TimeSpan.FromMinutes(2)); // time to answer the UAC prompt
            await server.WaitForConnectionAsync(connectTimeout.Token);
            using var reader = new StreamReader(server, Encoding.UTF8);
            while (!cancellationToken.IsCancellationRequested && await ReadLineAsync(reader, cancellationToken) is { } line)
            {
                if (SensorProtocol.Read(line, token) is not { } report)
                {
                    logger.LogWarning("Sensor pipe: a report with a bad token or shape was dropped");
                    continue;
                }

                lock (_gate)
                {
                    _report = report;
                    _reportAt = DateTimeOffset.UtcNow;
                }

                if (Phase != SensorHelperPhase.Running)
                {
                    logger.LogInformation("Sensor Helper reporting (CPU {Celsius}, problem {Problem})", report.CpuCelsius?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "none", report.Problem ?? "none");
                }

                SetPhase(SensorHelperPhase.Running);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped, or the helper never connected.
        }
        catch (IOException ex)
        {
            logger.LogDebug(ex, "Sensor pipe closed");
        }

        // A restart cancels this listener on purpose; only an unexpected end means "stopped".
        if (!cancellationToken.IsCancellationRequested && Phase is SensorHelperPhase.Starting or SensorHelperPhase.Running)
        {
            SetPhase(SensorHelperPhase.Stopped);
            logger.LogInformation("Sensor Helper stopped reporting");
        }
    }

    /// <summary>One line of at most <see cref="SensorProtocol.MaxLineChars"/>; a longer one ends the connection.</summary>
    private static async Task<string?> ReadLineAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var line = new StringBuilder();
        var buffer = new char[1];
        while (await reader.ReadAsync(buffer, cancellationToken) == 1)
        {
            if (buffer[0] == '\n')
            {
                return line.ToString();
            }

            if (line.Length >= SensorProtocol.MaxLineChars)
            {
                throw new IOException("Sensor report too long.");
            }

            line.Append(buffer[0]);
        }

        return null;
    }

    private void SetPhase(SensorHelperPhase phase)
    {
        Phase = phase;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
