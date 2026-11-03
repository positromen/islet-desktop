using System.Windows;
using Islet.Core.Activities;
using Islet.Core.Controls;
using Islet.Core.Settings;
using Islet.Platform.Audio;
using Microsoft.Extensions.Logging;

namespace Islet.App.Controls;

/// <summary>
/// CTL-04/06/07/18, ACT-08: the audio side of the Command center. Owns the endpoint watcher,
/// republishes its state on the UI thread, and turns a headphone connection into an activity with
/// an accent glow flash.
/// </summary>
public sealed class AudioControls(AudioEndpoints endpoints, IActivityEngine activities, ISettingsService settings, ILogger<AudioControls> logger) : IDisposable
{
    public const string HeadphonesActivity = "controls.headphones";

    /// <summary>Raised on the UI thread with the current speakers and microphone state.</summary>
    public event EventHandler<EndpointState>? Changed;

    public EndpointState State => endpoints.State;

    public void Start()
    {
        endpoints.Changed += OnChanged;
        endpoints.OutputArrived += OnArrived;
        endpoints.Start();
    }

    public void SetVolume(float level) => endpoints.SetVolume(level);

    public void ChangeVolume(float delta) => endpoints.ChangeVolume(delta);

    public void SetMuted(bool muted) => endpoints.SetMuted(muted);

    public void SetMicMuted(bool muted) => endpoints.SetMicMuted(muted);

    public void Dispose()
    {
        endpoints.Changed -= OnChanged;
        endpoints.OutputArrived -= OnArrived;
        endpoints.Dispose();
    }

    private void OnChanged(object? sender, EndpointState state) =>
        Application.Current?.Dispatcher.BeginInvoke(() => Changed?.Invoke(this, state));

    private void OnArrived(object? sender, (string Name, AudioFormFactor Form) device)
    {
        if (!settings.Current.Controls.HeadphoneAlerts || !AudioDevices.LooksLikeHeadphones(device.Form, device.Name))
        {
            return;
        }

        logger.LogInformation("Headphones connected ({Form})", device.Form);
        activities.Post(new ActivityRequest(
            HeadphonesActivity,
            "controls",
            ActivityPriority.Normal,
            "Headphones connected",
            device.Name,
            "\uE7F6",
            "#2FD3C0",
            TimeSpan.FromSeconds(3),
            CoalesceKey: HeadphonesActivity));
    }
}
