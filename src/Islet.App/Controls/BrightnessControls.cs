using System.Windows;
using Islet.Core.Activities;
using Islet.Core.Controls;
using Islet.Platform.Displays;
using Microsoft.Extensions.Logging;

namespace Islet.App.Controls;

/// <summary>
/// CTL-05/15: brightness for the Controls mode, and Islet's brightness OSD whenever the built-in
/// panel changes (keys, Windows or Islet). Screen reads and writes run off the UI thread because
/// DDC/CI is slow.
/// </summary>
public sealed class BrightnessControls(BrightnessWatcher watcher, IActivityEngine activities, ILogger<BrightnessControls> logger) : IDisposable
{
    public const string OsdId = "controls.brightness";

    public void Start()
    {
        watcher.Changed += OnChanged;
        watcher.Start();
        _ = LogTargetsAsync();
    }

    public static Task<IReadOnlyList<BrightnessTarget>> TargetsAsync() => Task.Run(Brightness.Targets);

    public static Task<bool> SetAsync(string id, int percent) => Task.Run(() => Brightness.Set(id, percent));

    public void Dispose()
    {
        watcher.Changed -= OnChanged;
        watcher.Dispose();
    }

    private void OnChanged(object? sender, int level) =>
        Application.Current?.Dispatcher.BeginInvoke(() =>
            activities.Post(new ActivityRequest(OsdId, "brightness", ActivityPriority.High, $"Brightness {level}%", null, level < 50 ? "\uEC8A" : "\uE706", null, TimeSpan.FromSeconds(1.5), CoalesceKey: OsdId)));

    private async Task LogTargetsAsync()
    {
        var targets = await TargetsAsync().ConfigureAwait(false);
        foreach (var t in targets)
        {
            logger.LogInformation("Brightness: {Name} ({Kind}) {State}", t.Name, t.BuiltIn ? "built-in, WMI" : "DDC/CI", t.Supported ? $"{t.Level}%" : "not supported");
        }

        if (targets.Count == 0)
        {
            logger.LogInformation("Brightness: no screen reports brightness");
        }
    }
}
