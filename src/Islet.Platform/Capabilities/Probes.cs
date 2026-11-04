using System.Management;
using System.Text.Json;
using Islet.Core.Capabilities;
using Islet.Platform.Windows;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Media.Control;
using Windows.Media.Devices;

namespace Islet.Platform.Capabilities;

/// <summary>PLT-08: the capability checks that run at startup. Each one explains why something is missing.</summary>
public static class Probes
{
    public static IReadOnlyList<ICapabilityProbe> All { get; } =
    [
        new OsBuildProbe(),
        new MediaSessionsProbe(),
        new AudioOutputsProbe(),
        new RadiosProbe(),
        new BrightnessProbe(),
        new SensorsProbe(),
        new OllamaProbe(),
        new PresentMonProbe(),
    ];
}

internal abstract class Probe(string id, string name) : ICapabilityProbe
{
    public string Id { get; } = id;

    public string Name { get; } = name;

    public abstract Task<Capability> ProbeAsync(CancellationToken cancellationToken);

    protected Capability Available(string? reason = null) => new(Id, Name, CapabilityState.Available, reason);

    protected Capability Partial(string reason, CapabilityFix? fix = null) => new(Id, Name, CapabilityState.Partial, reason, fix);

    protected Capability Unavailable(string reason, CapabilityFix? fix = null) => new(Id, Name, CapabilityState.Unavailable, reason, fix);
}

internal sealed class OsBuildProbe() : Probe("os.build", "Windows version")
{
    public override Task<Capability> ProbeAsync(CancellationToken cancellationToken)
    {
        var os = OsInfo.Current();
        return Task.FromResult(os.Build switch
        {
            >= OsInfo.Windows11Build22H2 => Available(os.ToString()),
            >= OsInfo.Windows10Build2004 => Partial($"{os}. Windows 10 works on a best-effort basis; some features need Windows 11 22H2.", new("Check for updates", "ms-settings:windowsupdate")),
            _ => Unavailable($"{os} is older than Islet supports.", new("Check for updates", "ms-settings:windowsupdate")),
        });
    }
}

internal sealed class MediaSessionsProbe() : Probe("media.sessions", "Media sessions (music)")
{
    public override async Task<Capability> ProbeAsync(CancellationToken cancellationToken)
    {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(cancellationToken);
        var count = manager.GetSessions().Count;
        return Available(count == 1 ? "1 app is playing or paused" : $"{count} apps are playing or paused");
    }
}

internal sealed class AudioOutputsProbe() : Probe("audio.outputs", "Audio outputs")
{
    public override async Task<Capability> ProbeAsync(CancellationToken cancellationToken)
    {
        var devices = await DeviceInformation.FindAllAsync(MediaDevice.GetAudioRenderSelector()).AsTask(cancellationToken);
        return devices.Count > 0
            ? Available(devices.Count == 1 ? "1 output device" : $"{devices.Count} output devices")
            : Unavailable("No audio output device is connected or enabled.", new("Open sound settings", "ms-settings:sound"));
    }
}

internal sealed class RadiosProbe() : Probe("radios", "Wi-Fi and Bluetooth radios")
{
    public override async Task<Capability> ProbeAsync(CancellationToken cancellationToken)
    {
        var access = await Radio.RequestAccessAsync().AsTask(cancellationToken);
        if (access != RadioAccessStatus.Allowed)
        {
            return Unavailable($"Windows didn't allow radio access ({access}).", new("Open radio privacy settings", "ms-settings:privacy-radios"));
        }

        var radios = await Radio.GetRadiosAsync().AsTask(cancellationToken);
        if (radios.Count == 0)
        {
            return Unavailable("No Wi-Fi or Bluetooth radio found.");
        }

        var list = string.Join(", ", radios.Select(r => $"{r.Kind} {(r.State == RadioState.On ? "on" : "off")}"));
        return Partial($"{list}. Switching them from Islet is checked in M5.");
    }
}

internal sealed class BrightnessProbe() : Probe("brightness", "Screen brightness")
{
    public override Task<Capability> ProbeAsync(CancellationToken cancellationToken) => Task.Run(
        () =>
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
                using var results = searcher.Get();
                var count = results.Count;
                foreach (var item in results)
                {
                    item.Dispose();
                }

                return count > 0
                    ? Available("Built-in display (WMI). External monitors (DDC/CI) are checked in M5.")
                    : Partial("No built-in display found. External monitors (DDC/CI) are checked in M5.");
            }
            catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.NotSupported || ex.ErrorCode == ManagementStatus.InvalidClass)
            {
                return Partial("This display doesn't report brightness over WMI. DDC/CI is checked in M5.");
            }
        },
        cancellationToken);
}

internal sealed class SensorsProbe() : Probe("sensors", "Temperatures and power")
{
    public override Task<Capability> ProbeAsync(CancellationToken cancellationToken) =>
        Task.Run(
            () =>
            {
                var gpu = SystemInfo.GpuTemperature.Read();
                return gpu.State != SystemInfo.GpuTemperatureState.NoSensor
                    ? Partial("GPU temperature from Windows (WDDM). CPU temperature and power need the optional Sensor Helper (Settings > Status).")
                    : Unavailable("CPU temperature and power need the optional Sensor Helper (Settings > Status).");
            },
            cancellationToken);
}

internal sealed class OllamaProbe() : Probe("ollama", "Ollama (local AI for Pip)")
{
    private static readonly Uri Endpoint = new("http://127.0.0.1:11434/api/version");

    public override async Task<Capability> ProbeAsync(CancellationToken cancellationToken)
    {
        // Loopback only: this never leaves the PC.
        using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(800) };
        try
        {
            using var response = await http.GetAsync(Endpoint, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return Unavailable($"Ollama answered with {(int)response.StatusCode}.");
            }

            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var version = json.RootElement.TryGetProperty("version", out var v) ? v.GetString() : null;
            return Available($"Ollama {version ?? "(unknown version)"} is running");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return Unavailable("Ollama isn't running. Chatting with Pip (M12) needs it.", new("Get Ollama", "https://ollama.com/download"));
        }
    }
}

internal sealed class PresentMonProbe() : Probe("presentmon", "PresentMon (FPS readings)")
{
    public override Task<Capability> ProbeAsync(CancellationToken cancellationToken)
    {
        // PATH folders are checked one level deep; only PresentMon's own install folder is searched recursively.
        var pathFolders = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(f => (Folder: f, Option: SearchOption.TopDirectoryOnly));
        var installFolder = (Folder: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Intel", "PresentMon"), Option: SearchOption.AllDirectories);
        foreach (var (folder, option) in pathFolders.Append(installFolder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (Directory.Exists(folder) && Directory.EnumerateFiles(folder, "PresentMon*.exe", option).Any())
                {
                    return Task.FromResult(Available($"Found in {folder}"));
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                // A PATH folder we can't read; keep looking.
            }
        }

        return Task.FromResult(Unavailable("PresentMon isn't installed. FPS readings (M6) need it.", new("Get PresentMon", "https://github.com/GameTechDev/PresentMon/releases")));
    }
}
