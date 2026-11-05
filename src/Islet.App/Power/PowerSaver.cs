using System.Windows;
using Islet.App.Motion;
using Islet.App.SystemStatus;
using Islet.Core.Activities;
using Islet.Core.Power;
using Islet.Core.Settings;
using Islet.Platform.Audio;
using Microsoft.Extensions.Logging;

namespace Islet.App.Power;

/// <summary>
/// PLT-20: decides when Islet runs lighter (battery below 20%, Windows Energy Saver, or the
/// owner's choice) and applies the parts it owns: the 30 fps animation cap and slower system
/// sampling. The visualizer, the ambient glow and the pet listen to <see cref="Changed"/>.
/// UI thread.
/// </summary>
public sealed class PowerSaver(ISettingsService settings, IActivityEngine activities, RenderLoop renderLoop, SystemSampler sampler, ILogger<PowerSaver> logger)
{
    private const string ActivityId = "power-saver";

    public PowerSaverState State { get; private set; } = PowerSaverState.Inactive;

    public bool Active => State.Active;

    public event EventHandler? Changed;

    public void Start()
    {
        PowerInfo.EnergySaverChanged += (_, _) => Later();
        SystemLoad.BatteryChanged += (_, _) => Later();
        settings.Changed += (_, e) =>
        {
            if (e.Current.General.PowerSaver != e.Previous.General.PowerSaver)
            {
                Later();
            }
        };
        Evaluate();
    }

    public void Evaluate()
    {
        var next = PowerSaverPolicy.Decide(settings.Current.General.PowerSaver, SystemLoad.Battery(), PowerInfo.EnergySaverOn);
        if (next == State)
        {
            return;
        }

        State = next;
        renderLoop.FrameCap = next.Active ? PowerSaverPolicy.FrameCap : 0;
        sampler.SetSlowdown(next.Active ? PowerSaverPolicy.SamplingSlowdown : 1);
        logger.LogInformation("Battery saver {State}{Reason}", next.Active ? "on" : "off", next.Active ? $" ({next.Reason})" : string.Empty);
        if (next.Active)
        {
            activities.Post(new ActivityRequest(
                ActivityId, "power", ActivityPriority.Ambient, "Battery saver", $"Islet runs lighter: {next.Reason}", "",
                Duration: TimeSpan.FromSeconds(8)));
        }
        else
        {
            activities.Dismiss(ActivityId);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Later() => Application.Current?.Dispatcher.BeginInvoke(Evaluate);
}
