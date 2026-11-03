using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Islet.App.Diagnostics;
using Islet.App.Hosting;
using Islet.Core;
using Islet.Core.Diagnostics;
using Islet.Core.Settings;
using Islet.Core.Storage;
using Islet.Platform.Process;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace Islet.App;

[SuppressMessage("Design", "CA1001", Justification = "The Application lives as long as the process; OnExit disposes the fields.")]
public partial class App : Application
{
    private readonly CancellationTokenSource _lifetime = new();
    private IHost? _host;
    private SingleInstance? _instance;
    private bool _quitting;

    // Startup is an event handler, so async void is allowed here; exceptions reach the crash handler.
    private async void OnStartup(object sender, StartupEventArgs e)
    {
        var clock = Stopwatch.StartNew();
        var options = StartupOptions.Parse(e.Args);

        _instance = SingleInstance.Acquire(options.WaitForPid is null ? TimeSpan.Zero : TimeSpan.FromSeconds(10));
        if (!_instance.IsFirst)
        {
            _instance.Signal(options switch
            {
                { Quit: true } => InstanceCommand.Quit,
                { DevCrash: true } => InstanceCommand.DevCrash,
                _ => InstanceCommand.ShowSettings,
            });
            Shutdown();
            return;
        }

        if (options.Quit || options.DevCrash)
        {
            // Nothing is running to quit or crash.
            Shutdown();
            return;
        }

        var paths = IsletPaths.ForCurrentUser();
        paths.EnsureCreated();
        var crashPolicy = new CrashPolicy(paths);
        var safeModeReason = options.SafeMode ? "Started with --safe-mode"
            : crashPolicy.SafeModeRequested ? "Two early crashes in a row"
            : string.Empty;
        var safeMode = safeModeReason.Length > 0;
        if (safeMode)
        {
            // PLT-21: software rendering for every window in this process.
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        }

        var recentLog = new RecentLog();
        AppHost.ConfigureLogging(paths, recentLog);
        var info = new AppInfo(options, safeMode, safeModeReason, DateTimeOffset.UtcNow);
        new CrashHandler(paths, crashPolicy, recentLog, info).Install(this);

        Log.Information(
            "{App} {Version} starting; {Runtime}; {Os}; safe mode {SafeMode} {Reason}",
            Branding.AppName, AppInfo.Version, AppInfo.RuntimeVersion, AppInfo.OsDescription, safeMode, safeModeReason);

        try
        {
            _host = AppHost.Build(e.Args, paths, info, recentLog, crashPolicy);
            await _host.StartAsync(_lifetime.Token);

            var settings = _host.Services.GetRequiredService<ISettingsService>();
            settings.Load();
            var database = _host.Services.GetRequiredService<IIsletDatabase>();
            await Task.Run(database.Initialize, _lifetime.Token);

            var delay = settings.Current.General.StartDelaySeconds;
            if (options.Background && delay > 0)
            {
                Log.Information("Started with Windows; waiting {Delay} s", delay);
                await Task.Delay(TimeSpan.FromSeconds(delay), _lifetime.Token);
            }

            _instance.Listen(command => Dispatcher.BeginInvoke(() => OnInstanceCommand(command)));
            _ = MarkHealthyLaterAsync(crashPolicy, _lifetime.Token);

            Log.Information("Started in {Elapsed} ms", clock.ElapsedMilliseconds);
            if (options.OpenSettings)
            {
                ShowSettings();
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            Log.Information("Startup cancelled because Islet is quitting");
        }
    }

    public void ShowSettings()
    {
        if (_quitting)
        {
            return;
        }

        Log.Information("Settings requested");
    }

    public async Task QuitAsync()
    {
        if (_quitting)
        {
            return;
        }

        _quitting = true;
        Log.Information("Quitting");
        await _lifetime.CancelAsync();
        if (_host is not null)
        {
            await _host.StopAsync(TimeSpan.FromSeconds(5));
            _host.Dispose();
        }

        await Log.CloseAndFlushAsync();
        Shutdown();
    }

    // Event handler (async void allowed).
    private async void OnInstanceCommand(InstanceCommand command)
    {
        Log.Information("Command from a second launch: {Command}", command);
        switch (command)
        {
            case InstanceCommand.Quit:
                await QuitAsync();
                break;
            case InstanceCommand.ShowSettings:
                ShowSettings();
                break;
            case InstanceCommand.DevCrash when AppInfo.IsDebugBuild:
                CrashNow();
                break;
            default:
                break;
        }
    }

    /// <summary>Developer menu "Crash now": proves the crash handler end to end.</summary>
    public static void CrashNow() =>
        throw new InvalidOperationException("Crash now (developer menu)");

    private static async Task MarkHealthyLaterAsync(CrashPolicy policy, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(CrashPolicy.EarlyWindow, cancellationToken);
            policy.MarkHealthy();
            Log.Information("Running for {Seconds} s; crash counter cleared", CrashPolicy.EarlyWindow.TotalSeconds);
        }
        catch (OperationCanceledException)
        {
            // Quit before the window ended; nothing to record.
        }
    }

    private void OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
    {
        Log.Information("Windows session ending ({Reason})", e.ReasonSessionEnding);
        Log.CloseAndFlush();
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        _instance?.Dispose();
        _lifetime.Dispose();
    }
}
