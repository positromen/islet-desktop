using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Islet.Core.Controls;
using NAudio.CoreAudioApi;

namespace Islet.Platform.Audio;

/// <summary>
/// CTL-17: the per-app sessions on the default speakers. A snapshot is cheap (a few
/// milliseconds), so the mixer refreshes while it's on screen and the rest of the time nothing runs.
/// Volume and mute apply to every session of an app.
/// </summary>
public static class AudioSessions
{
    public static IReadOnlyList<AudioSessionInfo> Snapshot()
    {
        var result = new List<AudioSessionInfo>();
        Each((session, pid) =>
        {
            if (session.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired)
            {
                return;
            }

            var (exe, description, processName) = Describe(pid);
            var volume = session.SimpleAudioVolume;
            result.Add(new AudioSessionInfo(
                pid,
                Mixer.NameFor(session.DisplayName, description, processName),
                exe,
                volume.Volume,
                volume.Mute,
                session.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive,
                session.IsSystemSoundsSession));
        });
        return result;
    }

    public static void SetVolume(IReadOnlyCollection<int> processIds, float level) =>
        Each((session, pid) =>
        {
            if (processIds.Contains(pid))
            {
                session.SimpleAudioVolume.Volume = Math.Clamp(level, 0f, 1f);
            }
        });

    public static void SetMuted(IReadOnlyCollection<int> processIds, bool muted) =>
        Each((session, pid) =>
        {
            if (processIds.Contains(pid))
            {
                session.SimpleAudioVolume.Mute = muted;
            }
        });

    private static void Each(Action<AudioSessionControl, int> action)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            if (!enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
            {
                return;
            }

            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var manager = device.AudioSessionManager;
            manager.RefreshSessions();
            var sessions = manager.Sessions;
            for (var i = 0; i < sessions.Count; i++)
            {
                using var session = sessions[i];
                action(session, (int)session.GetProcessID);
            }
        }
        catch (COMException)
        {
            // The device went away mid-enumeration; the next refresh sees the new one.
        }
    }

    private static (string? Exe, string? Description, string? Name) Describe(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            string? exe = null;
            string? description = null;
            try
            {
                exe = process.MainModule?.FileName;
                description = exe is null ? null : FileVersionInfo.GetVersionInfo(exe).FileDescription;
            }
            catch (Win32Exception)
            {
                // Elevated or protected processes don't share their path; the name is enough.
            }

            return (exe, description, process.ProcessName);
        }
        catch (ArgumentException)
        {
            return (null, null, null);
        }
        catch (InvalidOperationException)
        {
            return (null, null, null);
        }
    }
}
