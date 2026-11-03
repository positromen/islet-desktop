using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace Islet.Platform.Audio;

/// <summary>
/// MUS-20 (→ CTL-04, CTL-17 in M5): the default speakers' master volume and one app's own session
/// volume, through Core Audio. Every call re-reads the default device so a headset switch just works.
/// </summary>
public static class Volume
{
    private static readonly Dictionary<string, string> ProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["308046B0AF4A39CB"] = "firefox",
    };

    /// <summary>Master volume 0–1, or null when no output device exists.</summary>
    public static float? Master
    {
        get
        {
            using var device = DefaultDevice();
            return device?.AudioEndpointVolume.MasterVolumeLevelScalar;
        }
    }

    /// <summary>Changes the master volume by <paramref name="delta"/> (0–1 scale); returns the new level.</summary>
    public static float? ChangeMaster(float delta)
    {
        using var device = DefaultDevice();
        if (device is null)
        {
            return null;
        }

        var endpoint = device.AudioEndpointVolume;
        var level = Math.Clamp(endpoint.MasterVolumeLevelScalar + delta, 0f, 1f);
        endpoint.MasterVolumeLevelScalar = level;
        if (level > 0 && endpoint.Mute)
        {
            endpoint.Mute = false;
        }

        return level;
    }

    /// <summary>
    /// Changes the session volume of every audio session owned by the app behind
    /// <paramref name="appUserModelId"/> (browsers play from helper processes). Returns the new level.
    /// </summary>
    public static float? ChangeApp(string appUserModelId, float delta)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appUserModelId);
        var name = ProcessNames.GetValueOrDefault(appUserModelId)
            ?? (appUserModelId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? appUserModelId[..^4] : appUserModelId);
        using var device = DefaultDevice();
        if (device is null)
        {
            return null;
        }

        var sessions = device.AudioSessionManager.Sessions;
        float? result = null;
        for (var i = 0; i < sessions.Count; i++)
        {
            using var session = sessions[i];
            if (!string.Equals(ProcessName(session.GetProcessID), name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var volume = session.SimpleAudioVolume;
            var level = Math.Clamp(volume.Volume + delta, 0f, 1f);
            volume.Volume = level;
            result = level;
        }

        return result;
    }

    private static MMDevice? DefaultDevice()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            return enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
                ? enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
                : null;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static string? ProcessName(uint pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
