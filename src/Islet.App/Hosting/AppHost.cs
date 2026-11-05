using System.IO;
using Islet.App.Diagnostics;
using Islet.App.Island;
using Islet.App.Motion;
using Islet.App.Shell;
using Islet.App.Tray;
using Islet.Core;
using Islet.Core.Activities;
using Islet.Core.Capabilities;
using Islet.Core.Diagnostics;
using Islet.Core.Settings;
using Islet.Core.Signals;
using Islet.Core.Startup;
using Islet.Core.Storage;
using Islet.Platform.Capabilities;
using Islet.Platform.Input;
using Islet.Platform.Startup;
using Islet.Platform.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;

namespace Islet.App.Hosting;

/// <summary>Builds the generic host: logging plus every service, registered for dependency injection.</summary>
internal static class AppHost
{
    public static void ConfigureLogging(IsletPaths paths, RecentLog recentLog)
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Is(AppInfo.IsDebugBuild ? LogEventLevel.Debug : LogEventLevel.Information)
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(paths.Logs, "islet-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileTimeLimit: TimeSpan.FromDays(7),
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}",
                formatProvider: System.Globalization.CultureInfo.InvariantCulture)
            .WriteTo.Sink(new RecentLogSink(recentLog))
            .CreateLogger();
    }

    public static IHost Build(string[] args, IShell shell, IsletPaths paths, AppInfo info, RecentLog recentLog, CrashPolicy crashPolicy)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ApplicationName = Branding.AppName,
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = AppInfo.IsDebugBuild ? Environments.Development : Environments.Production,
        });

        builder.Services.AddSerilog(Log.Logger, dispose: false);

        builder.Services.AddSingleton(shell);
        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton(info);
        builder.Services.AddSingleton(recentLog);
        builder.Services.AddSingleton<IRecentLog>(recentLog);
        builder.Services.AddSingleton(crashPolicy);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(Redactor.ForCurrentUser());

        builder.Services.AddSingleton<ISignalBus, SignalBus>();
        builder.Services.AddSingleton<ICapabilityRegistry, CapabilityRegistry>();
        builder.Services.AddSingleton<ISettingsService>(sp => new SettingsService(
            paths,
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SettingsService>>(),
            sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton<IIsletDatabase>(sp => new IsletDatabase(
            paths,
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<IsletDatabase>>()));

        builder.Services.AddSingleton<IStartupRegistration, RunKeyStartupRegistration>();
        builder.Services.AddSingleton<StartWithWindows>();
        builder.Services.AddSingleton<TrayIconHost>();
        builder.Services.AddSingleton<HookThread>();
        builder.Services.AddSingleton<GlobalHotkeys>();
        builder.Services.AddSingleton<MouseClickWatcher>();
        builder.Services.AddSingleton<ForegroundWatcher>();
        builder.Services.AddSingleton<RenderLoop>();
        builder.Services.AddSingleton<Islet.App.Power.PowerSaver>();
        builder.Services.AddSingleton<IslandController>();
        builder.Services.AddSingleton<Islet.App.Pet.PetController>();
        builder.Services.AddSingleton<Islet.App.Pet.PetReactions>();
        builder.Services.AddSingleton<Islet.Platform.Input.KeyboardActivity>();
        builder.Services.AddSingleton<Islet.Platform.Audio.AudioEndpoints>();
        builder.Services.AddSingleton<Islet.Platform.Input.VolumeKeyHook>();
        builder.Services.AddSingleton<Islet.App.Controls.AudioControls>();
        builder.Services.AddSingleton<Islet.Platform.Displays.BrightnessWatcher>();
        builder.Services.AddSingleton<Islet.App.Controls.BrightnessControls>();
        builder.Services.AddSingleton<Islet.App.Controls.PowerControls>();
        builder.Services.AddSingleton<Islet.App.Controls.ConnectivityControls>();
        builder.Services.AddSingleton<Islet.Platform.Devices.DeviceWatchers>();
        builder.Services.AddSingleton<Islet.App.Controls.DeviceControls>();
        builder.Services.AddSingleton(sp => new Islet.App.Island.Modes.ControlsServices(
            sp.GetRequiredService<Islet.App.Controls.AudioControls>(),
            sp.GetRequiredService<Islet.App.Controls.BrightnessControls>(),
            sp.GetRequiredService<Islet.App.Controls.PowerControls>(),
            sp.GetRequiredService<Islet.App.Controls.ConnectivityControls>(),
            sp.GetRequiredService<Islet.App.Controls.DeviceControls>()));
        builder.Services.AddSingleton<Islet.App.SystemStatus.SensorHelper>();
        builder.Services.AddSingleton<Islet.App.SystemStatus.SystemSampler>();
        builder.Services.AddSingleton<Islet.App.SystemStatus.CompactReadings>();
        builder.Services.AddSingleton<Islet.App.SystemStatus.UsageAlertService>();
        builder.Services.AddSingleton<Islet.Core.SystemStatus.SystemHistory>();
        builder.Services.AddSingleton<Islet.App.SystemStatus.HistoryRecorder>();
        builder.Services.AddSingleton<Islet.App.SystemStatus.DashboardService>();
        builder.Services.AddSingleton<Islet.Core.Calendar.CalendarStore>();
        builder.Services.AddSingleton(_ =>
        {
            // Built here, not through IHttpClientFactory: its logging writes request URLs, and a
            // calendar's address is a secret.
            var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Islet/0.1 (Windows desktop companion; calendar)");
            return new Islet.Core.Calendar.FeedFetcher(http);
        });
        builder.Services.AddSingleton<Islet.App.Calendar.CalendarService>();
        builder.Services.AddSingleton<Islet.App.Calendar.CalendarCountdown>();

        builder.Services.AddSingleton<Islet.Core.Timers.TimerStore>();

        builder.Services.AddSingleton<Islet.App.Timers.TimerService>();
        builder.Services.AddSingleton<Islet.App.Notifications.NotifyBridge>();

        builder.Services.AddSingleton<Islet.App.Notifications.IdleMessageService>();
        builder.Services.AddSingleton<Islet.App.Developer.DeveloperActions>();
        builder.Services.AddSingleton<Islet.Core.Music.IMediaSource, Islet.Platform.Media.GsmtcMediaSource>();
        builder.Services.AddSingleton<Islet.App.Music.MusicService>();
        builder.Services.AddSingleton(_ =>
        {
            var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd(Islet.Core.Music.Lyrics.LrclibClient.UserAgent);
            return http;
        });
        builder.Services.AddSingleton<Islet.Core.Music.Lyrics.ILyricsClient, Islet.Core.Music.Lyrics.LrclibClient>();
        builder.Services.AddSingleton<Islet.Core.Music.Lyrics.LyricsService>();
        builder.Services.AddSingleton<Islet.Platform.Audio.LoopbackBandsProducer>();
        builder.Services.AddSingleton<Islet.App.Music.VisualizerController>();
        builder.Services.AddSingleton<Islet.App.Music.NowPlayingAnnouncer>();
        builder.Services.AddSingleton<Islet.Platform.Ipc.PipeServer>();
        builder.Services.AddSingleton<Islet.App.Agents.BridgeInstaller>();
        builder.Services.AddSingleton<Islet.Core.Agents.AgentSessionTracker>();
        builder.Services.AddSingleton<Islet.App.Agents.AgentHub>();
        builder.Services.AddSingleton<Islet.App.Agents.IAgentEventSink>(sp => sp.GetRequiredService<Islet.App.Agents.AgentHub>());
        builder.Services.AddSingleton<Islet.App.Agents.AgentBridge>();
        builder.Services.AddSingleton(sp => new Islet.Core.Agents.DecisionScheduler(sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton<Islet.App.Agents.DecisionBroker>();
        builder.Services.AddSingleton<Islet.App.Agents.ClaudeUsageService>();
        builder.Services.AddSingleton<Islet.App.Agents.ClaudeAccountUsage>();
        builder.Services.AddSingleton<Islet.Platform.Clipboard.ClipboardWatcher>();
        builder.Services.AddSingleton<Islet.App.ClipHistory.ClipboardService>();
        builder.Services.AddSingleton<Islet.App.ClipHistory.LinkPreviewService>();
        builder.Services.AddSingleton<Islet.App.Capture.CaptureService>();
        builder.Services.AddSingleton<Islet.App.Capture.OcrService>();
        builder.Services.AddSingleton<Islet.App.Tools.ColorPickerService>();
        builder.Services.AddSingleton<Islet.App.Tools.DrawSession>();
        builder.Services.AddSingleton<Islet.App.Tools.CurrencyService>();
        builder.Services.AddSingleton<Islet.App.Tools.KeepAwakeService>();
        builder.Services.AddSingleton<Islet.Platform.Launcher.AppIndex>();
        builder.Services.AddSingleton<Islet.Core.Launcher.LaunchHistory>();
        builder.Services.AddSingleton<Islet.App.Launcher.LauncherService>();
        builder.Services.AddSingleton<Islet.Core.Shelf.ShelfStore>();
        builder.Services.AddSingleton<Islet.Core.Storage.BackupStore>();
        builder.Services.AddSingleton<Islet.App.Backups.BackupService>();
        builder.Services.AddSingleton<Islet.App.Updates.UpdateService>();
        builder.Services.AddSingleton<Islet.App.Tools.FfmpegService>();
        builder.Services.AddSingleton<Islet.App.Tools.VoiceMemoService>();
        builder.Services.AddSingleton<Islet.App.Phone.PhoneService>();
        builder.Services.AddSingleton<Islet.Core.Agents.Usage.UsageStore>();
        builder.Services.AddSingleton<Islet.App.Agents.UsageTracker>();
        builder.Services.AddSingleton<Islet.App.Agents.UsageAlerts>();
        builder.Services.AddSingleton<Islet.App.Shelf.ShelfService>();
        builder.Services.AddSingleton(sp => new Islet.Core.Agents.AgentAlertPolicy(sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton<Islet.App.Agents.AgentAlerts>();
        builder.Services.AddSingleton<Islet.Core.Agents.AgentHistory>();
        builder.Services.AddSingleton(sp => new Islet.Core.Agents.Hooks.HookConnector(
            paths.AgentConnections, Path.Combine(paths.Bin, Islet.Core.Agents.Hooks.HookConfig.ExeName), sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton<Islet.Core.Secrets.ISecretStore, Islet.Platform.Secrets.CredentialStore>();
        builder.Services.AddSingleton<Islet.App.Island.Modes.IslandModuleCatalog>();
        builder.Services.AddSingleton<Islet.App.Themes.AccentResolver>();
        // Every producer posts through the notification gate (the owner's rules), never to the engine directly.

        builder.Services.AddSingleton<ActivityEngine>();

        builder.Services.AddSingleton<Islet.App.Notifications.NotificationSounds>();
        builder.Services.AddSingleton<Islet.Core.History.ActivityHistory>();

        builder.Services.AddSingleton<Islet.App.Notifications.NotificationGate>();

        builder.Services.AddSingleton<IActivityEngine>(sp => sp.GetRequiredService<Islet.App.Notifications.NotificationGate>());
        foreach (var probe in Probes.All)
        {
            builder.Services.AddSingleton(probe);
        }

        return builder.Build();
    }
}
