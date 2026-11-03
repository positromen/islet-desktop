using Islet.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Islet.Core.Startup;

/// <summary>The sign-in launch entry (HKCU Run in Islet.Platform).</summary>
public interface IStartupRegistration
{
    /// <summary>The command line Windows runs at sign-in, or null when there is no entry.</summary>
    string? ReadCommand();

    void Write(string command);

    void Remove();
}

/// <summary>PLT-16 / ISL-20: keeps the Run entry in step with the "Start with Windows" setting.</summary>
public sealed class StartWithWindows(
    IStartupRegistration registration,
    ISettingsService settings,
    ILogger<StartWithWindows> logger) : IDisposable
{
    private string? _executable;

    public static string CommandFor(string executable) => $"\"{executable}\" {StartupOptions.BackgroundSwitch}";

    /// <summary>Applies the setting now and on every change. Also repairs the entry after the exe moved.</summary>
    public void Start(string executable)
    {
        _executable = executable;
        Apply(settings.Current.General.StartWithWindows);
        settings.Changed += OnSettingsChanged;
    }

    public void Dispose() => settings.Changed -= OnSettingsChanged;

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Previous.General.StartWithWindows != e.Current.General.StartWithWindows)
        {
            Apply(e.Current.General.StartWithWindows);
        }
    }

    private void Apply(bool enabled)
    {
        if (_executable is null)
        {
            return;
        }

        var wanted = CommandFor(_executable);
        var current = registration.ReadCommand();
        if (enabled && !string.Equals(current, wanted, StringComparison.OrdinalIgnoreCase))
        {
            registration.Write(wanted);
            logger.LogInformation("Start with Windows turned on");
        }
        else if (!enabled && current is not null)
        {
            registration.Remove();
            logger.LogInformation("Start with Windows turned off; entry removed");
        }
    }
}
