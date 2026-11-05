using System.Diagnostics;
using System.Globalization;
using Islet.Core;
using Islet.Core.Storage;
using Microsoft.Extensions.Logging;

namespace Islet.App.Backups;

/// <summary>
/// PLT-14: one backup a day (checked at start and every hour, taken off the UI thread), plus
/// manual backups and restore from Settings. A restore is applied at the next start, so Islet
/// restarts itself to finish it.
/// </summary>
public sealed class BackupService(BackupStore store, ILogger<BackupService> logger) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Timer? _timer;

    public BackupStore Store => store;

    public void Start() => _timer = new Timer(_ => _ = DailyAsync(), null, TimeSpan.FromSeconds(30), TimeSpan.FromHours(1));

    public async Task<BackupInfo?> DailyAsync()
    {
        try
        {
            return store.HasOneFromToday(TimeZoneInfo.Local) ? null : await CreateAsync("daily");
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            logger.LogWarning(ex, "Daily backup failed");
            return null;
        }
    }

    public async Task<BackupInfo> CreateAsync(string reason)
    {
        await _gate.WaitAsync();
        try
        {
            var clock = Stopwatch.StartNew();
            var backup = await Task.Run(() => store.Create(reason));
            logger.LogInformation("Backup ({Reason}) taken in {Elapsed} ms, {Bytes} bytes", reason, clock.ElapsedMilliseconds, backup.Bytes);
            return backup;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Marks the backup for restore and restarts Islet, which applies it before anything loads.</summary>
    public async Task RestoreAndRestartAsync(BackupInfo backup)
    {
        await _gate.WaitAsync();
        try
        {
            await Task.Run(() => store.RequestRestore(backup));
        }
        finally
        {
            _gate.Release();
        }

        logger.LogInformation("Restore of {Backup} requested; restarting", System.IO.Path.GetFileName(backup.Folder));
        if (Environment.ProcessPath is { } exe)
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            start.ArgumentList.Add(StartupOptions.WaitForPidSwitch);
            start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            start.ArgumentList.Add(StartupOptions.OpenSettingsSwitch);
            Process.Start(start)?.Dispose();
        }

        await ((App)System.Windows.Application.Current).QuitAsync();
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _gate.Dispose();
    }
}
