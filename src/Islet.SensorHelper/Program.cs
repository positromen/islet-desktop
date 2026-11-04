using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using Islet.Core.SystemStatus;
using Islet.SensorHelper;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

// Islet.SensorHelper --parent <islet pid> --token <token>
// Connects out to Islet's sensor pipe and writes one report every 2 s until Islet exits or the
// pipe closes. It reads nothing from the pipe and takes no other input: the elevated side has
// nothing another process can drive.

if (!TryParse(args, out var parentId, out var token))
{
    return 2;
}

Process parent;
try
{
    parent = Process.GetProcessById(parentId);
}
catch (ArgumentException)
{
    return 3;
}

using (parent)
{
    var elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    // Motherboard and controller only for their fan sensors (SuperIO or embedded controller).
    var computer = new Computer { IsCpuEnabled = true, IsMotherboardEnabled = true, IsControllerEnabled = true };
    try
    {
        computer.Open();

        // Not PipeOptions.CurrentUserOnly: elevated, the token's owner is Administrators rather than
        // the user, so that check rejects Islet's own pipe. Checked instead: the pipe's server is the
        // Islet process that launched this helper, so a squatted pipe gets nothing.
        using var pipe = new NamedPipeClientStream(".", SensorProtocol.PipeName, PipeDirection.Out);
        pipe.Connect(5000);
        if (!Native.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var serverId) || serverId != parentId)
        {
            Log($"pipe server is process {serverId}, not Islet ({parentId}); nothing sent");
            return 5;
        }

        Log($"reporting to Islet ({(elevated ? "elevated" : "not elevated")})");
        using var writer = new StreamWriter(pipe) { AutoFlush = true, NewLine = "\n" };
        while (!parent.HasExited)
        {
            writer.WriteLine(SensorProtocol.Write(Read(computer, elevated, token)));
            Thread.Sleep(SensorProtocol.Every);
        }
    }
    catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
    {
        // Islet closed the pipe or never opened it: nothing to report to.
        Log($"stopped: {ex.GetType().Name}: {ex.Message}");
        return 4;
    }
    finally
    {
        computer.Close();
    }
}

return 0;

static SensorReport Read(Computer computer, bool elevated, string token)
{
    double? celsius = null;
    double? watts = null;
    foreach (var cpu in computer.Hardware.Where(h => h.HardwareType == HardwareType.Cpu))
    {
        cpu.Update();
        // Without driver access LHM keeps the sensors but reports 0, which is no reading at all.
        var temperatures = cpu.Sensors.Where(s => s.SensorType == SensorType.Temperature && s.Value > 0).ToList();

        // AMD reports "Core (Tctl/Tdie)", Intel "CPU Package"; otherwise the hottest sensor.
        var preferred = temperatures.FirstOrDefault(s => s.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) || s.Name.Equals("CPU Package", StringComparison.OrdinalIgnoreCase))
            ?? temperatures.MaxBy(s => s.Value);
        celsius ??= preferred?.Value;
        watts ??= cpu.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Power && s.Value > 0 && s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase))?.Value;
    }

    var fans = new List<FanReading>();
    foreach (var hardware in computer.Hardware.Where(h => h.HardwareType is HardwareType.Motherboard or HardwareType.EmbeddedController or HardwareType.Cooler))
    {
        foreach (var sensor in hardware.SubHardware.Prepend(hardware).SelectMany(Updated).Where(s => s.SensorType == SensorType.Fan && s.Value > 0))
        {
            fans.Add(new FanReading(sensor.Name, (int)Math.Round(sensor.Value!.Value)));
        }
    }

    string? problem = null;
    if (celsius is null)
    {
        problem = !elevated ? SensorProtocol.ProblemNotElevated : !PawnIoInstalled() ? SensorProtocol.ProblemPawnIo : SensorProtocol.ProblemNoSensor;
    }

    return new SensorReport(token, celsius is { } c ? Math.Round(c, 1) : null, watts is { } w ? Math.Round(w, 1) : null, problem) { Fans = fans };
}

static IEnumerable<ISensor> Updated(IHardware hardware)
{
    hardware.Update();
    return hardware.Sensors;
}

// One line per start or stop in Islet's log folder; never the token or any reading.
static void Log(string message)
{
    try
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Islet", "logs");
        Directory.CreateDirectory(folder);
        File.AppendAllText(Path.Combine(folder, "sensor-helper.log"), $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        // Logging is best effort; the helper keeps working without it.
    }
}

static bool PawnIoInstalled()
{
    using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
    return key is not null;
}

static bool TryParse(string[] args, out int parentId, out string token)
{
    parentId = 0;
    token = string.Empty;
    for (var i = 0; i + 1 < args.Length; i += 2)
    {
        switch (args[i])
        {
            case "--parent" when int.TryParse(args[i + 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var pid):
                parentId = pid;
                break;
            case "--token":
                token = args[i + 1];
                break;
            default:
                return false;
        }
    }

    return parentId > 0 && token.Length >= 32;
}
