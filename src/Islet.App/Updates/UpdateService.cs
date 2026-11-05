using System.IO;
using System.Net.Http;
using Islet.Core.Activities;
using Islet.Core.Settings;
using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Sources;

namespace Islet.App.Updates;

/// <summary>What a check found, in words for Settings.</summary>
public sealed record UpdateCheck(string? NewVersion, string Message);

/// <summary>
/// PLT-12: updates from the project's GitHub Releases through Velopack. "Check now" in Settings
/// always works in the installed app; the daily check is a network feature and starts off
/// (Settings > Network use). A development build isn't installed, so it only says so.
/// </summary>
public sealed class UpdateService(ISettingsService settings, IActivityEngine activities, ILogger<UpdateService> logger) : IDisposable
{
    public const string Repository = "https://github.com/positromen/islet-desktop";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private UpdateManager? _manager;
    private UpdateInfo? _found;
    private Timer? _daily;

    public bool Installed => Manager?.IsInstalled == true;

    public string CurrentVersion => Manager?.CurrentVersion?.ToString() ?? Hosting.AppInfo.Version;

    private UpdateManager? Manager
    {
        get
        {
            try
            {
                return _manager ??= new UpdateManager(new GithubSource(Repository, accessToken: null, prerelease: false));
            }
            catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or IOException)
            {
                logger.LogDebug(ex, "Velopack isn't available here");
                return null;
            }
        }
    }

    public void Start()
    {
        _daily = new Timer(_ => _ = DailyAsync(), null, TimeSpan.FromMinutes(2), TimeSpan.FromHours(24));
    }

    public async Task<UpdateCheck> CheckAsync()
    {
        if (!Installed)
        {
            return new(null, "Updates work in the installed app. This copy runs from a build folder.");
        }

        await _gate.WaitAsync();
        try
        {
            _found = await Manager!.CheckForUpdatesAsync();
            logger.LogInformation("Update check: {Result}", _found?.TargetFullRelease.Version.ToString() ?? "up to date");
            return _found is null
                ? new(null, $"You have the latest version ({CurrentVersion}).")
                : new(_found.TargetFullRelease.Version.ToString(), $"Version {_found.TargetFullRelease.Version} is ready to download.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Update check failed");
            return new(null, "Couldn't reach GitHub to check. Try again later.");
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Downloads the update found by the last check, then lets Islet close cleanly while it's applied and restarted.</summary>
    public async Task InstallAsync(IProgress<int>? progress = null)
    {
        if (_found is not { } update || Manager is not { } manager)
        {
            return;
        }

        await manager.DownloadUpdatesAsync(update, p => progress?.Report(p));
        logger.LogInformation("Update {Version} downloaded; restarting to apply", update.TargetFullRelease.Version);
        manager.WaitExitThenApplyUpdates(update.TargetFullRelease, silent: false, restart: true);
        await ((App)System.Windows.Application.Current).QuitAsync();
    }

    public void Dispose()
    {
        _daily?.Dispose();
        _gate.Dispose();
    }

    private async Task DailyAsync()
    {
        if (!settings.Current.General.CheckForUpdates || !Installed)
        {
            return;
        }

        var check = await CheckAsync();
        if (check.NewVersion is { } version)
        {
            activities.Post(new ActivityRequest(
                "update", "updates", ActivityPriority.Ambient, $"Islet {version} is available", "Settings > General to install", "",
                Duration: TimeSpan.FromSeconds(12)));
        }
    }
}
