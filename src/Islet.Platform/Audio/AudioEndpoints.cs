using System.Runtime.InteropServices;
using Islet.Core.Controls;
using Microsoft.Extensions.Logging;
using NAudio.CoreAudioApi;

namespace Islet.Platform.Audio;

/// <summary>
/// CTL-04/06/07/18: the default speakers and microphone, kept in sync both ways. Volume and mute
/// changes from anywhere arrive through Core Audio callbacks, which only copy the values they carry
/// (calling back into the audio stack from them can deadlock). Default-device and device-state
/// changes come through NAudio's notification client, marshalled to the thread that called
/// <see cref="Start"/> (the UI thread). Events may be raised on Core Audio's threads.
/// </summary>
public sealed class AudioEndpoints : IDisposable
{
    private readonly ILogger<AudioEndpoints> _logger;
    private readonly Lock _gate = new();
    private MMDeviceEnumerator? _enumerator;
    private MMDeviceNotificationClient? _notifications;
    private MMDevice? _output;
    private MMDevice? _input;

    public AudioEndpoints(ILogger<AudioEndpoints> logger) => _logger = logger;

    /// <summary>Volume, mute or the default device changed.</summary>
    public event EventHandler<EndpointState>? Changed;

    /// <summary>An output device became active (plugged in or turned on): its name and form factor.</summary>
    public event EventHandler<(string Name, AudioFormFactor Form)>? OutputArrived;

    /// <summary>An output device went away (unplugged, turned off or disabled).</summary>
    public event EventHandler<(string Name, AudioFormFactor Form)>? OutputLeft;

    public EndpointState State { get; private set; } = new(null, null, false, null, null, AudioFormFactor.Unknown);

    public void Start()
    {
        lock (_gate)
        {
            if (_enumerator is not null)
            {
                return;
            }

            try
            {
                _enumerator = new MMDeviceEnumerator();
                _notifications = _enumerator.CreateNotificationClient(useSynchronizationContext: true);
                _notifications.DefaultDeviceChanged += OnDefaultDeviceChanged;
                _notifications.DeviceStateChanged += OnDeviceStateChanged;
            }
            catch (COMException ex)
            {
                _logger.LogWarning(ex, "Core Audio isn't available");
                _enumerator = null;
                return;
            }

            Rebind();
        }
    }

    public void SetVolume(float level) => WithOutput(d =>
    {
        d.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(level, 0f, 1f);
        if (level > 0 && d.AudioEndpointVolume.Mute)
        {
            d.AudioEndpointVolume.Mute = false;
        }
    });

    public void ChangeVolume(float delta) => WithOutput(d =>
    {
        var level = Math.Clamp(d.AudioEndpointVolume.MasterVolumeLevelScalar + delta, 0f, 1f);
        d.AudioEndpointVolume.MasterVolumeLevelScalar = level;
        if (level > 0 && d.AudioEndpointVolume.Mute)
        {
            d.AudioEndpointVolume.Mute = false;
        }
    });

    public void SetMuted(bool muted) => WithOutput(d => d.AudioEndpointVolume.Mute = muted);

    public void SetMicMuted(bool muted)
    {
        lock (_gate)
        {
            try
            {
                if (_input is not null)
                {
                    _input.AudioEndpointVolume.Mute = muted;
                }
            }
            catch (COMException ex)
            {
                _logger.LogWarning(ex, "Microphone mute failed");
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Unbind();
            if (_notifications is not null)
            {
                _notifications.DefaultDeviceChanged -= OnDefaultDeviceChanged;
                _notifications.DeviceStateChanged -= OnDeviceStateChanged;
                _notifications.Dispose();
                _notifications = null;
            }

            if (_enumerator is not null)
            {
                _enumerator.Dispose();
                _enumerator = null;
            }
        }
    }

    private void OnDefaultDeviceChanged(object? sender, DefaultDeviceChangedEventArgs e)
    {
        if (e.Role is Role.Multimedia or Role.Communications)
        {
            lock (_gate)
            {
                Rebind();
            }
        }
    }

    private void OnDeviceStateChanged(object? sender, DeviceStateChangedEventArgs e)
    {
        lock (_gate)
        {
            try
            {
                using var device = _enumerator?.GetDevice(e.DeviceId);
                if (device is { DataFlow: DataFlow.Render })
                {
                    var info = (device.FriendlyName, FormOf(device));
                    if (e.NewState == DeviceState.Active)
                    {
                        OutputArrived?.Invoke(this, info);
                    }
                    else
                    {
                        OutputLeft?.Invoke(this, info);
                    }
                }
            }
            catch (COMException ex)
            {
                _logger.LogDebug(ex, "Reading an arriving device failed");
            }
        }
    }

    private void Rebind()
    {
        Unbind();
        if (_enumerator is null)
        {
            return;
        }

        try
        {
            if (_enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
            {
                _output = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                _output.AudioEndpointVolume.OnVolumeNotification += OnOutputVolume;
            }

            if (_enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Communications))
            {
                _input = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
                _input.AudioEndpointVolume.OnVolumeNotification += OnInputVolume;
            }
        }
        catch (COMException ex)
        {
            _logger.LogWarning(ex, "Binding the default audio devices failed");
        }

        Publish();
    }

    private void Unbind()
    {
        if (_output is not null)
        {
            _output.AudioEndpointVolume.OnVolumeNotification -= OnOutputVolume;
            _output.Dispose();
            _output = null;
        }

        if (_input is not null)
        {
            _input.AudioEndpointVolume.OnVolumeNotification -= OnInputVolume;
            _input.Dispose();
            _input = null;
        }
    }

    // Core Audio threads: copy the values the notification carries, never call back into Core Audio.
    private void OnOutputVolume(AudioVolumeNotificationData data)
    {
        State = State with { Volume = data.MasterVolume, Muted = data.Muted };
        Changed?.Invoke(this, State);
    }

    private void OnInputVolume(AudioVolumeNotificationData data)
    {
        State = State with { MicMuted = data.Muted };
        Changed?.Invoke(this, State);
    }

    private void Publish()
    {
        try
        {
            State = new EndpointState(
                _output?.FriendlyName,
                _output?.AudioEndpointVolume.MasterVolumeLevelScalar,
                _output?.AudioEndpointVolume.Mute == true,
                _input?.FriendlyName,
                _input?.AudioEndpointVolume.Mute,
                _output is null ? AudioFormFactor.Unknown : FormOf(_output));
        }
        catch (COMException ex)
        {
            _logger.LogDebug(ex, "Reading the audio state failed");
            return;
        }

        Changed?.Invoke(this, State);
    }

    private void WithOutput(Action<MMDevice> action)
    {
        lock (_gate)
        {
            try
            {
                if (_output is not null)
                {
                    action(_output);
                }
            }
            catch (COMException ex)
            {
                _logger.LogWarning(ex, "Changing the speakers failed");
            }
        }
    }

    private static AudioFormFactor FormOf(MMDevice device)
    {
        try
        {
            var store = device.Properties;
            return store.Contains(PropertyKeys.PKEY_AudioEndpoint_FormFactor) && store[PropertyKeys.PKEY_AudioEndpoint_FormFactor].Value is uint form && form <= 10
                ? (AudioFormFactor)form
                : AudioFormFactor.Unknown;
        }
        catch (COMException)
        {
            return AudioFormFactor.Unknown;
        }
    }
}
