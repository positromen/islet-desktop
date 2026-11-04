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
public sealed class AudioControls(AudioEndpoints endpoints, IActivityEngine activities, ISettingsService settings, Islet.Platform.Input.VolumeKeyHook keys, ILogger<AudioControls> logger) : IDisposable
{
    public const string HeadphonesActivity = Islet.Core.Pet.PetActivityReactions.HeadphonesId;

    /// <summary>Raised on the UI thread with the current speakers and microphone state.</summary>
    public event EventHandler<EndpointState>? Changed;

    public EndpointState State => endpoints.State;

    private EndpointState? _shown;

    public void Start()
    {
        endpoints.Changed += OnChanged;
        endpoints.OutputArrived += OnArrived;
        endpoints.OutputLeft += OnLeft;
        endpoints.Start();
        _shown = endpoints.State;
        settings.Changed += OnSettingsChanged;
        ApplyKeys(settings.Current.Controls.Normalized());
    }

    public void SetVolume(float level) => endpoints.SetVolume(level);

    public void ChangeVolume(float delta) => endpoints.ChangeVolume(delta);

    public void SetMuted(bool muted) => endpoints.SetMuted(muted);

    public void SetMicMuted(bool muted) => endpoints.SetMicMuted(muted);

    public void Dispose()
    {
        endpoints.Changed -= OnChanged;
        endpoints.OutputArrived -= OnArrived;
        endpoints.OutputLeft -= OnLeft;
        settings.Changed -= OnSettingsChanged;
        keys.Dispose();
        endpoints.Dispose();
    }

    private void OnChanged(object? sender, EndpointState state) =>
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            // ACT-03: whoever changed it (keys, the Windows flyout, an app), the island shows it.
            if (VolumeOsd.For(_shown, state) is { } osd)
            {
                activities.Post(new ActivityRequest(osd.Id, "volume", ActivityPriority.High, osd.Title, null, osd.Glyph, null, TimeSpan.FromSeconds(1.5), CoalesceKey: osd.Id, Banner: VolumeOsd.BannerFor(osd, state)));
            }

            _shown = state;
            Changed?.Invoke(this, state);
        });

    // CTL-14: the volume-key hook runs only while the owner's switch is on.
    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Current.Controls.ReplaceVolumeFlyout != e.Previous.Controls.ReplaceVolumeFlyout)
        {
            ApplyKeys(e.Current.Controls.Normalized());
        }
    }

    private void ApplyKeys(ControlsSettings controls) =>
        _ = controls.ReplaceVolumeFlyout ? keys.StartAsync(OnVolumeKey) : keys.StopAsync();

    // Thread pool: Core Audio's callback then raises the island's OSD (ACT-03).
    private void OnVolumeKey(VolumeKey key)
    {
        if (key == VolumeKey.Mute)
        {
            endpoints.SetMuted(!endpoints.State.Muted);
        }
        else
        {
            endpoints.ChangeVolume(VolumeKeys.Step(key, settings.Current.Controls.Normalized().WheelStepPercent));
        }
    }

    private void OnLeft(object? sender, (string Name, AudioFormFactor Form) device)
    {
        if (!settings.Current.Controls.HeadphoneAlerts || !AudioDevices.LooksLikeHeadphones(device.Form, device.Name))
        {
            return;
        }

        logger.LogInformation("Headphones disconnected ({Form})", device.Form);
        _ = AnnounceLeftAsync(device.Name);
    }

    // Windows switches the default output a moment after the headphones go; wait for it so the
    // alert can say where the sound went. Amber glow: attention, not an error.
    private async Task AnnounceLeftAsync(string name)
    {
        var before = endpoints.State.OutputName;
        for (var i = 0; i < 8 && endpoints.State.OutputName == before; i++)
        {
            await Task.Delay(100).ConfigureAwait(true);
        }

        var now = endpoints.State.OutputName;
        var subtitle = now is not null && now != name ? $"Now playing on {now}" : name;
        activities.Post(new ActivityRequest(
            HeadphonesActivity,
            "controls",
            ActivityPriority.Normal,
            "Headphones disconnected",
            subtitle,
            "\uE7F6",
            "#FFB020",
            TimeSpan.FromSeconds(3.5),
            CoalesceKey: HeadphonesActivity));
    }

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
