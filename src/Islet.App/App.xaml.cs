using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Islet.App.Developer;
using Islet.App.Diagnostics;
using Islet.App.Hosting;
using Islet.App.Island;
using Islet.App.Settings;
using Islet.App.Shell;
using Islet.App.Tray;
using Islet.Core;
using Islet.Core.Capabilities;
using Islet.Core.Diagnostics;
using Islet.Core.Settings;
using Islet.Core.Startup;
using Islet.Core.Storage;
using Islet.Platform.Input;
using Islet.Platform.Process;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Islet.App;

[SuppressMessage("Design", "CA1001", Justification = "The Application lives as long as the process; OnExit disposes the fields.")]
public partial class App : Application, IShell
{
    private readonly CancellationTokenSource _lifetime = new();
    private IHost? _host;
    private SingleInstance? _instance;
    private HudWindow? _hud;
    private SettingsWindow? _settingsWindow;
    private bool _quitting;

    private IServiceProvider Services => _host?.Services ?? throw new InvalidOperationException("Islet hasn't started yet.");

    public bool IsHudVisible => _hud?.IsVisible == true;

    // Startup is an event handler, so async void is allowed here; exceptions reach the crash handler.
    private async void OnStartup(object sender, StartupEventArgs e)
    {
        var clock = Stopwatch.StartNew();
        var options = StartupOptions.Parse(e.Args);
#if DEBUG
        if (options.DevPipSheet is { } sheet)
        {
            Islet.App.Pet.PipSheet.Render(sheet);
            Shutdown();
            return;
        }

        if (options.DevPetSheet is { } petSheet)
        {
            Islet.App.Pet.SpriteSheet.Render(petSheet);
            Shutdown();
            return;
        }
#endif


        if (options.WipeDataAfterPid is { } wipeAfter)
        {
            FinishWipe(wipeAfter);
            return;
        }

        _instance = SingleInstance.Acquire(options.WaitForPid is null ? TimeSpan.Zero : TimeSpan.FromSeconds(10));
        if (!_instance.IsFirst)
        {
            if (AppInfo.IsDebugBuild && options.DevAction is { } devAction)
            {
                QueueDevAction(devAction);
            }

            _instance.Signal(options switch
            {
                { Quit: true } => InstanceCommand.Quit,
                { DevCrash: true } => InstanceCommand.DevCrash,
                { OpenAgentSettings: true } => InstanceCommand.ShowAgentSettings,
                { OpenPetSettings: true } => InstanceCommand.ShowPetSettings,
                { OpenControlsSettings: true } => InstanceCommand.ShowControlsSettings,
                { OpenStatusSettings: true } => InstanceCommand.ShowStatusSettings,
                { OpenHistorySettings: true } => InstanceCommand.ShowHistorySettings,
                { OpenCalendarSettings: true } => InstanceCommand.ShowCalendarSettings,
                { OpenNotificationSettings: true } => InstanceCommand.ShowNotificationSettings,
                { FindPet: true } => InstanceCommand.FindPet,
                { DevAction: not null } when AppInfo.IsDebugBuild => InstanceCommand.DevAction,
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

        Islet.App.Accessibility.TitleBarNames.Register();
        var recentLog = new RecentLog();
        AppHost.ConfigureLogging(paths, recentLog);
        var info = new AppInfo(options, safeMode, safeModeReason, DateTimeOffset.UtcNow);
        new CrashHandler(paths, crashPolicy, recentLog, info).Install(this);

        Log.Information(
            "{App} {Version} starting; {Runtime}; {Os}; safe mode {SafeMode} {Reason}",
            Branding.AppName, AppInfo.Version, AppInfo.RuntimeVersion, AppInfo.OsDescription, safeMode, safeModeReason);

        try
        {
            ApplicationThemeManager.Apply(
                ApplicationThemeManager.GetSystemTheme() == SystemTheme.Light ? ApplicationTheme.Light : ApplicationTheme.Dark,
                safeMode ? WindowBackdropType.None : WindowBackdropType.Mica,
                updateAccent: true);

            // PLT-15: a restore chosen last run is applied before anything reads settings or data.
            if (Islet.Core.Storage.BackupStore.ApplyPendingRestore(paths) is { } restored)
            {
                Log.Information("Restored backup {Backup}", System.IO.Path.GetFileName(restored.Folder));
            }

            _host = AppHost.Build(e.Args, this, paths, info, recentLog, crashPolicy);
            await _host.StartAsync(_lifetime.Token);

            var settings = Services.GetRequiredService<ISettingsService>();
            settings.Load();
            var database = Services.GetRequiredService<IIsletDatabase>();
            await Task.Run(database.Initialize, _lifetime.Token);

            if (Environment.ProcessPath is { } exe)
            {
                Services.GetRequiredService<StartWithWindows>().Start(exe);
            }

            var delay = settings.Current.General.StartDelaySeconds;
            if (options.Background && delay > 0)
            {
                Log.Information("Started with Windows; waiting {Delay} s", delay);
                await Task.Delay(TimeSpan.FromSeconds(delay), _lifetime.Token);
            }

            Services.GetRequiredService<TrayIconHost>().Create();
            Services.GetRequiredService<Islet.App.Power.PowerSaver>().Start();
            Services.GetRequiredService<IslandController>().Start();
            Services.GetRequiredService<Islet.App.Pet.PetController>().Start();
            Services.GetRequiredService<Islet.App.Pet.PetReactions>().Start();
            Services.GetRequiredService<Islet.App.Launcher.LauncherService>().Start();
            Services.GetRequiredService<Islet.App.Agents.UsageTracker>().Start();
            Services.GetRequiredService<Islet.App.Agents.UsageAlerts>().Start();
            Services.GetRequiredService<Islet.App.Backups.BackupService>().Start();
            Services.GetRequiredService<Islet.App.Updates.UpdateService>().Start();
            var shelf = Services.GetRequiredService<Islet.App.Shelf.ShelfService>();
            var islands = Services.GetRequiredService<IslandController>();
            islands.FilesWelcome = () => !shelf.Dragging;
            islands.FilesDropped += (_, paths) => shelf.Add([.. paths]);
            Services.GetRequiredService<Islet.App.Controls.AudioControls>().Start();
            Services.GetRequiredService<Islet.App.Controls.BrightnessControls>().Start();
            Services.GetRequiredService<Islet.App.Controls.PowerControls>().Start();
            Services.GetRequiredService<Islet.App.Controls.ConnectivityControls>().Start();
            Services.GetRequiredService<Islet.App.Controls.DeviceControls>().Start();
            Services.GetRequiredService<Islet.App.SystemStatus.CompactReadings>().Start();
            Services.GetRequiredService<Islet.App.SystemStatus.UsageAlertService>().Start();
            Services.GetRequiredService<Islet.App.SystemStatus.HistoryRecorder>().Start();
            Services.GetRequiredService<Islet.App.Calendar.CalendarService>().Start();
            Services.GetRequiredService<Islet.App.Calendar.CalendarCountdown>().Start();

            Services.GetRequiredService<Islet.App.Timers.TimerService>().Start();
            Services.GetRequiredService<Islet.App.Notifications.IdleMessageService>().Start();
            Services.GetRequiredService<Islet.App.Music.VisualizerController>().Start();
            Services.GetRequiredService<Islet.App.Music.NowPlayingAnnouncer>().Start();
            Services.GetRequiredService<Islet.App.Agents.DecisionBroker>().Start();
        Services.GetRequiredService<Islet.App.Agents.ClaudeAccountUsage>().Start();
        Services.GetRequiredService<Islet.App.ClipHistory.ClipboardService>().Start();
            Services.GetRequiredService<Islet.App.Agents.AgentAlerts>().Start();
            Services.GetRequiredService<Islet.App.Agents.AgentBridge>().Start();
            PruneAgentHistory(settings.Current.Agents.Normalized().HistoryDays);
            await RegisterShortcutsAsync();
            _instance.Listen(command => Dispatcher.BeginInvoke(() => OnInstanceCommand(command)));
            _ = MarkHealthyLaterAsync(crashPolicy, _lifetime.Token);
            _ = ProbeCapabilitiesAsync(_lifetime.Token);

            Log.Information("Started in {Elapsed} ms", clock.ElapsedMilliseconds);
            if (options.OpenSettings || settings.LoadWarning is not null)
            {
                ShowSettings();
                if (options.OpenAgentSettings)
                {
                    _settingsWindow?.ShowPage(typeof(Settings.Pages.AgentsPage));
                }
                else if (options.OpenPetSettings)
                {
                    _settingsWindow?.ShowPage(typeof(Settings.Pages.PetPage));
                }
                else if (options.OpenControlsSettings)
                {
                    _settingsWindow?.ShowPage(typeof(Settings.Pages.ControlsPage));
                }
                else if (options.OpenStatusSettings)
                {
                    _settingsWindow?.ShowPage(typeof(Settings.Pages.StatusPage));
                }
                else if (options.OpenHistorySettings)
                {
                    _settingsWindow?.ShowPage(typeof(Settings.Pages.HistoryPage));
                }
                else if (options.OpenCalendarSettings)
                {
                    _settingsWindow?.ShowPage(typeof(Settings.Pages.CalendarPage));
                }
                else if (options.OpenNotificationSettings)
                {
                    _settingsWindow?.ShowPage(typeof(Settings.Pages.NotificationsPage));
                }
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            Log.Information("Startup cancelled because Islet is quitting");
        }
    }

    private const string DevActionFolder = "dev-actions";

    // One file per launch, so two launches at once (one signal, since the event is auto-reset) both run.
    private static void QueueDevAction(string id)
    {
        var folder = System.IO.Path.Combine(IsletPaths.ForCurrentUser().Root, DevActionFolder);
        System.IO.Directory.CreateDirectory(folder);
        System.IO.File.WriteAllText(System.IO.Path.Combine(folder, $"{DateTime.UtcNow.Ticks:D20}-{Guid.NewGuid():N}.txt"), id);
    }

    private void RunDevAction()
    {
        var folder = System.IO.Path.Combine(IsletPaths.ForCurrentUser().Root, DevActionFolder);
        if (!System.IO.Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in System.IO.Directory.GetFiles(folder, "*.txt").Order(StringComparer.Ordinal))
        {
            string id;
            try
            {
                id = System.IO.File.ReadAllText(file).Trim();
                System.IO.File.Delete(file);
            }
            catch (System.IO.IOException)
            {
                continue; // Still being written; the next signal picks it up.
            }

            var ran = Services.GetRequiredService<Islet.App.Developer.DeveloperActions>().Run(id);
            Log.Information("Developer action {Id}: {Result}", id, ran ? "ran" : "unknown id");
        }
    }

    /// <summary>PET-09: the pet pops up next to the pointer.</summary>
    public void FindPet() => Services.GetRequiredService<Islet.App.Pet.PetController>().FindMe();

    /// <summary>TLS-07: the monitor under the pointer, the active window, or a region (physical pixels).</summary>
    public string? Capture(Islet.Core.Capture.CaptureKind kind, Islet.Core.Island.PixelRect? region = null)
    {
        var capture = Services.GetRequiredService<Islet.App.Capture.CaptureService>();
        return kind switch
        {
            Islet.Core.Capture.CaptureKind.Window => capture.Window(Islet.Platform.Windows.Focus.Foreground()),
            Islet.Core.Capture.CaptureKind.Region when region is { } area => capture.Region(area),
            _ => capture.Screen(),
        };
    }

    /// <summary>TLS-09: the screenshot editor for an image.</summary>
    public Islet.App.Capture.EditorWindow OpenEditor(Islet.Core.Capture.CapturedImage image, bool activate = true)
    {
        var editor = new Islet.App.Capture.EditorWindow(Services.GetRequiredService<Islet.App.Capture.CaptureService>(), Services.GetRequiredService<Islet.App.Island.IslandController>().Palette, image, Services.GetRequiredService<Islet.App.Capture.OcrService>().Lens) { ShowActivated = activate, Topmost = !activate };
        editor.Show();
        return editor;
    }

    private Islet.App.Capture.EditorWindow? _demoEditor;

    /// <summary>Developer menu: an editor on a capture, edited by code (no focus taken), its result saved.</summary>
    public void EditorDemo()
    {
        _demoEditor?.Close();
        var image = Islet.Platform.Capture.ScreenCapture.Region(new Islet.Core.Island.PixelRect(0, 0, 800, 500));
        _demoEditor = OpenEditor(image, activate: false);
        _demoEditor.Apply([
            new Islet.Core.Capture.ArrowOp(new(60, 420), new(300, 220), Islet.Core.Activities.ActivityBanner.Red, 5),
            new Islet.Core.Capture.BoxOp(new Islet.Core.Island.PixelRect(40, 40, 260, 160), Islet.Core.Activities.ActivityBanner.Green, 4),
            new Islet.Core.Capture.HighlightOp(new Islet.Core.Island.PixelRect(40, 200, 360, 240), Islet.Core.Activities.ActivityBanner.Amber),
            new Islet.Core.Capture.TextOp(new(420, 40), "Islet editor", Islet.Core.Activities.ActivityBanner.Ink, 30),
            new Islet.Core.Capture.PixelateOp(new Islet.Core.Island.PixelRect(420, 120, 780, 360), 16),
        ]);
        Services.GetRequiredService<Islet.App.Capture.CaptureService>().Save(_demoEditor.Result, Islet.Core.Capture.CaptureKind.Region);
    }

    public void CloseEditorDemo() => _demoEditor?.Close();

    /// <summary>TLS-05: Ctrl+Alt+O. Pick a region; its text goes to the clipboard.</summary>
    public Task<string?> ReadText(Islet.Core.Capture.CapturedImage image) => Services.GetRequiredService<Islet.App.Capture.OcrService>().ReadAndCopyAsync(image);

    /// <summary>Developer menu: the colour at a screen point, picked as a click would.</summary>
    public string PickColorAt(int x, int y) => Islet.Core.Color.ColorFormats.Hex(Services.GetRequiredService<Islet.App.Tools.ColorPickerService>().PickAt(x, y));

    /// <summary>Developer menu: opens the ink layer, draws a stroke, logs the count, closes, logs it again.</summary>
    public async Task DrawSelfTestAsync()
    {
        var draw = Services.GetRequiredService<Islet.App.Tools.DrawSession>();
        draw.Toggle();
        draw.DrawTestStroke();
        var open = draw.StrokeCount;
        await Task.Delay(1200);
        draw.Toggle();
        Log.Information("Draw self-test: {Open} stroke while open, layer open after closing: {Still}", open, draw.Open);
    }

    /// <summary>
    /// The Tools box takes the keyboard without a click (harder than a real click, which Windows
    /// favours), then hands it back on close. Runs only after 20 s without input, so no keystroke of
    /// the owner's can land in the island.
    /// </summary>
    public async Task ToolsKeyboardSelfTestAsync()
    {
        if (Islet.Platform.Input.UserInput.IdleFor() < TimeSpan.FromSeconds(20))
        {
            Log.Information("Tools keyboard self-test skipped: the owner is active");
            return;
        }

        var island = Services.GetRequiredService<Islet.App.Island.IslandController>();
        var before = Islet.Platform.Windows.Focus.Foreground();
        island.Open("tools", pin: true);
        await Task.Delay(900);
        var view = Islet.App.Island.Modes.ToolsView.Shown;
        var took = view?.TakeKeyboard() ?? false;
        await Task.Delay(1500); // The foreground change re-applies the island's settings meanwhile.
        island.Apply();
        await Task.Delay(300);
        var kept = view?.HasKeyboard == true && ReferenceEquals(view, Islet.App.Island.Modes.ToolsView.Shown);
        island.CloseAll();
        await Task.Delay(900);
        var back = Islet.Platform.Windows.Focus.Foreground() == before;
        Log.Information("Tools keyboard self-test: view {View}, took {Took}, kept {Kept}, focus back {Back}", view is not null, took, kept, back);
    }

    /// <summary>
    /// TLS-23: Ctrl+Alt+L opens the island on Tools with the box holding the keyboard; pressed again
    /// it closes. Not pinned, so a click elsewhere closes it too.
    /// </summary>
    public void OpenLauncher()
    {
        var island = Services.GetRequiredService<Islet.App.Island.IslandController>();
        if (Islet.App.Island.Modes.ToolsView.Shown is { HasKeyboard: true })
        {
            island.CloseAll();
            return;
        }

        island.Open("tools");

        // The view appears with the expand animation; give it the keyboard once it's on screen.
        var tries = 0;
        var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        wait.Tick += (_, _) =>
        {
            if ((Islet.App.Island.Modes.ToolsView.Shown is { IsVisible: true } view && view.FocusForSearch()) || ++tries > 30)
            {
                wait.Stop();
            }
        };
        wait.Start();
    }

    /// <summary>
    /// The launcher end to end: Ctrl+Alt+L's path, "notepad" ranks Notepad first, it opens, and the
    /// Notepad it opened is closed again (never one the owner had open). Runs only after 20 s idle.
    /// </summary>
    public async Task LauncherSelfTestAsync()
    {
        if (Islet.Platform.Input.UserInput.IdleFor() < TimeSpan.FromSeconds(20))
        {
            Log.Information("Launcher self-test skipped: the owner is active");
            return;
        }

        var launcher = Services.GetRequiredService<Islet.App.Launcher.LauncherService>();
        var started = DateTime.Now;
        var opened = System.Diagnostics.Stopwatch.StartNew();
        OpenLauncher();
        while (Islet.App.Island.Modes.ToolsView.Shown is not { HasKeyboard: true } && opened.ElapsedMilliseconds < 2000)
        {
            await Task.Delay(20);
        }

        var focusMs = opened.ElapsedMilliseconds;
        var view = Islet.App.Island.Modes.ToolsView.Shown;
        var focused = view?.HasKeyboard ?? false;
        var search = System.Diagnostics.Stopwatch.StartNew();
        var names = view?.SearchFor("notepad") ?? [];
        var searchMs = search.Elapsed.TotalMilliseconds;
        var top = names.Count > 0 ? names[0] : null;
        var launched = top == "Notepad" && launcher.Search("notepad", 1) is [var first] && launcher.Launch(first.Entry);
        Services.GetRequiredService<Islet.App.Island.IslandController>().CloseAll();
        System.Diagnostics.Process? notepad = null;
        for (var i = 0; i < 40 && notepad is null && launched; i++)
        {
            await Task.Delay(100);
            notepad = System.Diagnostics.Process.GetProcessesByName("Notepad").FirstOrDefault(p => { try { return p.StartTime >= started; } catch (InvalidOperationException) { return false; } catch (System.ComponentModel.Win32Exception) { return false; } });
        }

        notepad?.Kill();
        Log.Information("Launcher self-test: {Apps} apps indexed, keyboard {Focused} after {FocusMs} ms, search {SearchMs:0.0} ms, top result {Top}, Notepad started {Started}",
            launcher.AppCount, focused, focusMs, searchMs, top == "Notepad" ? "Notepad" : "something else", notepad is not null);
    }

    /// <summary>Dev: three sample files (a folder, a text file, a PNG) on the shelf, which opens; logs what a drag out carries.</summary>
    public void ShelfSamples()
    {
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Islet shelf samples");
        System.IO.Directory.CreateDirectory(folder);
        var note = System.IO.Path.Combine(folder, "notes.txt");
        System.IO.File.WriteAllText(note, "Islet shelf sample");
        var picture = System.IO.Path.Combine(folder, "gradient.png");
        var bitmap = new System.Windows.Media.Imaging.WriteableBitmap(160, 120, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null);
        var pixels = new byte[160 * 120 * 4];
        for (var i = 0; i < 160 * 120; i++)
        {
            pixels[(i * 4) + 0] = (byte)(i % 160 * 255 / 160);
            pixels[(i * 4) + 1] = (byte)(i / 160 * 255 / 120);
            pixels[(i * 4) + 2] = 200;
            pixels[(i * 4) + 3] = 255;
        }

        bitmap.WritePixels(new System.Windows.Int32Rect(0, 0, 160, 120), pixels, 160 * 4, 0);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = System.IO.File.Create(picture))
        {
            encoder.Save(file);
        }

        var tone = System.IO.Path.Combine(folder, "tone.wav");
        using (var writer = new System.IO.BinaryWriter(System.IO.File.Create(tone)))
        {
            const int rate = 22050;
            writer.Write("RIFF"u8);
            writer.Write(36 + (rate * 2));
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(rate);
            writer.Write(rate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(rate * 2);
            for (var i = 0; i < rate; i++)
            {
                writer.Write((short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 8000));
            }
        }

        var shelf = Services.GetRequiredService<Islet.App.Shelf.ShelfService>();
        shelf.Add([folder, note, picture, tone]);
        var data = Islet.App.Shelf.ShelfService.DataFor(shelf.Items.Take(2));
        Serilog.Log.Information("Shelf self-check: {Count} items, drag-out carries {Files} file paths", shelf.Items.Count, (data.GetData(System.Windows.DataFormats.FileDrop) as string[])?.Length ?? 0);
        Services.GetRequiredService<IslandController>().Open("shelf", pin: true);
    }

    /// <summary>
    /// PLT-22, first half: everything outside the data folder goes now (hooks put back, saved keys,
    /// the startup entry); then a helper copy of Islet waits for this one to exit and deletes the folder.
    /// </summary>
    public async Task WipeAllDataAsync()
    {
        var steps = Islet.Core.Storage.DataWipe.RemoveOutsideData(
            Services.GetRequiredService<Islet.Core.Agents.Hooks.HookConnector>(),
            Services.GetRequiredService<Islet.Core.Secrets.ISecretStore>(),
            Services.GetRequiredService<IStartupRegistration>());
        Log.Information("Wipe: {Hooks} hook connections removed, {Secrets} saved keys deleted, startup entry {Startup}", steps.HooksRemoved, steps.SecretsRemoved, steps.StartupEntryRemoved ? "removed" : "absent");
        if (Environment.ProcessPath is { } exe)
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            start.ArgumentList.Add(StartupOptions.WipeDataSwitch);
            start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Process.Start(start)?.Dispose();
        }

        await QuitAsync();
    }

    public void DevWipePreview()
    {
        var paths = Services.GetRequiredService<IsletPaths>();
        var hooks = Services.GetRequiredService<Islet.Core.Agents.Hooks.HookConnector>().Connections;
        var secrets = Services.GetRequiredService<Islet.Core.Secrets.ISecretStore>().List();
        var startup = Services.GetRequiredService<IStartupRegistration>().ReadCommand() is not null;
        var files = System.IO.Directory.EnumerateFiles(paths.Root, "*", System.IO.SearchOption.AllDirectories).ToList();
        Log.Information(
            "Wipe preview: {Hooks} hook connections, {Secrets} saved keys [{Names}], startup entry {Startup}, data folder {Files} files / {Bytes} bytes",
            hooks.Count, secrets.Count, string.Join(",", secrets), startup ? "present" : "absent", files.Count, files.Sum(f => new System.IO.FileInfo(f).Length));
    }

    public void DevExportReport()
    {
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "islet-report-check");
        var file = Islet.Core.Diagnostics.ReportBundle.Export(
            Services.GetRequiredService<IsletPaths>(), Services.GetRequiredService<Islet.Core.Diagnostics.Redactor>(), "dev summary", folder, DateTimeOffset.Now);
        Log.Information("Dev report exported: {File}", file);
    }

    // PLT-22, second half, in the helper: nothing here may create files under the data folder (no logging).
    private void FinishWipe(int pid)
    {
        try
        {
            using var old = Process.GetProcessById(pid);
            old.WaitForExit(TimeSpan.FromSeconds(30));
        }
        catch (ArgumentException)
        {
            // Already gone.
        }

        var left = Islet.Core.Storage.DataWipe.DeleteDataFolder(IsletPaths.ForCurrentUser());
        System.Windows.MessageBox.Show(
            left == 0
                ? $"{Branding.AppName}'s data is removed from this PC. You can uninstall {Branding.AppName} now, or start it again for a fresh setup."
                : $"{Branding.AppName}'s data is removed, except {left} file(s) another program still had open in {IsletPaths.ForCurrentUser().Root}. You can delete that folder yourself.",
            Branding.AppName,
            System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Information);
        Shutdown();
    }

    public void DevPowerSaver(Islet.Core.Power.PowerSaverMode mode)
    {
        Services.GetRequiredService<ISettingsService>().Update(s => s with { General = s.General with { PowerSaver = mode } });
        Dispatcher.BeginInvoke(() =>
        {
            var saver = Services.GetRequiredService<Islet.App.Power.PowerSaver>();
            var loop = Services.GetRequiredService<Islet.App.Motion.RenderLoop>();
            var probe = new FrameProbe(TimeSpan.FromSeconds(1), frames => Log.Information(
                "Dev saver: mode {Mode}; active {Active} ({Reason}); frame cap {Cap}; {Frames} frames in 1 s",
                mode, saver.Active, saver.State.Reason, loop.FrameCap, frames));
            loop.Start(probe);
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    /// <summary>Counts render frames for a while (developer check of the battery-saver cap).</summary>
    private sealed class FrameProbe(TimeSpan length, Action<int> done) : Islet.App.Motion.IAnimated
    {
        private double _elapsed;
        private int _frames;

        public bool Tick(double seconds)
        {
            _frames++;
            _elapsed += seconds;
            if (_elapsed < length.TotalSeconds)
            {
                return true;
            }

            done(_frames);
            return false;
        }
    }

    // Developer action (async void allowed).
    public async void DevBackupNow()
    {
        var service = Services.GetRequiredService<Islet.App.Backups.BackupService>();
        var backup = await service.CreateAsync("manual");
        Log.Information(
            "Dev backup: {Folder}; {Count} kept; differs in [{Differs}]",
            System.IO.Path.GetFileName(backup.Folder), service.Store.List().Count, string.Join(",", service.Store.SettingsDifferences(backup)));
    }

    public void ShelfClear() => Services.GetRequiredService<Islet.App.Shelf.ShelfService>().Clear();

    /// <summary>Dev: converts the newest image on the shelf to WebP (as the chip does) and logs the result.</summary>
    public async Task ShelfConvertAsync()
    {
        var output = await Islet.App.Island.Modes.ShelfView.ConvertNewestAsync(Services.GetRequiredService<Islet.App.Shelf.ShelfService>(), "WebP");
        var size = output is not null && System.IO.File.Exists(output) ? new System.IO.FileInfo(output).Length : 0;
        Log.Information("Shelf convert self-check: WebP written {Written}, {Bytes} bytes", output is not null, size);
    }

    /// <summary>The Tools mode's tiles: the island closes first so it isn't in the frozen screen.</summary>
    public Islet.App.Island.Modes.ToolsActions ToolsActions() => new(
        () => FromIsland(() => StartSnip()),
        () => FromIsland(StartOcr),
        () => FromIsland(() => Services.GetRequiredService<Islet.App.Tools.ColorPickerService>().Start()),
        () => FromIsland(() => Services.GetRequiredService<Islet.App.Tools.DrawSession>().Toggle()),
        () => FromIsland(ToggleClipboard),
        () => Services.GetRequiredService<Islet.App.Tools.KeepAwakeService>().Toggle(),
        () => Services.GetRequiredService<Islet.App.Tools.KeepAwakeService>().On,
        () => Services.GetRequiredService<Islet.App.Island.IslandController>().CloseAll(),
        () => _ = Services.GetRequiredService<Islet.App.Tools.VoiceMemoService>().ToggleAsync(),
        () => Services.GetRequiredService<Islet.App.Tools.VoiceMemoService>().Recording,
        () => FromIsland(ToggleMemos),
        () => FromIsland(ToggleWallpaper),
        () => FromIsland(ReceiveFromPhone));

    /// <summary>PHN-02: a session for the phone to send files to the PC.</summary>
    public void ReceiveFromPhone() =>
        Islet.App.Phone.PhoneWindow.Open(Services.GetRequiredService<Islet.App.Phone.PhoneService>(), Services.GetRequiredService<Islet.App.Island.IslandController>().Palette, Islet.Core.Phone.TransferDirection.Receive, []);

    /// <summary>PHN-03: a session offering these files (from the shelf) for the phone to download.</summary>
    public void SendToPhone(IReadOnlyList<string> paths)
    {
        var offered = paths
            .Where(System.IO.File.Exists)
            .Select((p, i) => new Islet.Platform.Phone.OfferedFile($"f{i}", p, System.IO.Path.GetFileName(p), new System.IO.FileInfo(p).Length))
            .ToList();
        Islet.App.Phone.PhoneWindow.Open(Services.GetRequiredService<Islet.App.Phone.PhoneService>(), Services.GetRequiredService<Islet.App.Island.IslandController>().Palette, Islet.Core.Phone.TransferDirection.Send, offered);
    }

    /// <summary>TLS-20: the wallpaper picker.</summary>
    public void ToggleWallpaper() =>
        Islet.App.Tools.WallpaperWindow.Toggle(Services.GetRequiredService<Islet.App.Island.IslandController>().Palette);

    /// <summary>Dev: a 2 s tone encoded to a memo (no microphone), so the list has a real M4A.</summary>
    public static async Task MemoSampleAsync()
    {
        var folder = Islet.App.Tools.VoiceMemoService.Folder;
        System.IO.Directory.CreateDirectory(folder);
        var wav = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "islet-memo-sample.wav");
        using (var writer = new System.IO.BinaryWriter(System.IO.File.Create(wav)))
        {
            const int rate = 22050;
            const int samples = rate * 2;
            writer.Write("RIFF"u8);
            writer.Write(36 + (samples * 2));
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(rate);
            writer.Write(rate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(samples * 2);
            for (var i = 0; i < samples; i++)
            {
                writer.Write((short)(Math.Sin(2 * Math.PI * 523 * i / rate) * 6000));
            }
        }

        var made = await Islet.Platform.Audio.MemoRecorder.EncodeAsync(wav, System.IO.Path.Combine(folder, "Islet sample tone.m4a"));
        System.IO.File.Delete(wav);
        Log.Information("Memo sample: encoded {Made}", made);
    }

    /// <summary>Dev: the sample memo is listed, renamed, refused a bad name, and deleted to the Recycle Bin.</summary>
    public void MemoSelfTest()
    {
        var memos = Services.GetRequiredService<Islet.App.Tools.VoiceMemoService>();
        var sample = Islet.App.Tools.VoiceMemoService.List().FirstOrDefault(m => m.Name == "Islet sample tone");
        if (sample is null)
        {
            Log.Information("Memo self-test: no sample memo (run memo-sample first)");
            return;
        }

        var bad = memos.Rename(sample, "what?");
        var renamed = memos.Rename(sample, "Islet sample renamed");
        var after = Islet.App.Tools.VoiceMemoService.List().FirstOrDefault(m => m.Name == "Islet sample renamed");
        var deleted = after is not null && memos.Delete(after);
        var gone = Islet.App.Tools.VoiceMemoService.List().All(m => !m.Name.StartsWith("Islet sample", StringComparison.Ordinal));
        Log.Information("Memo self-test: bad name refused {Refused}, renamed {Renamed}, deleted {Deleted}, gone from the list {Gone}", bad is not null, renamed is null && after is not null, deleted, gone);
    }

    /// <summary>Dev: fetches previews of two public pages and checks a router address is refused.</summary>
    public async Task LinkPreviewSelfTestAsync()
    {
        var previews = Services.GetRequiredService<Islet.App.ClipHistory.LinkPreviewService>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var plain = await previews.GetAsync("https://example.com/");
        var plainMs = watch.ElapsedMilliseconds;
        var rich = await previews.GetAsync("https://github.com/");
        foreach (var site in new[] { "https://www.youtube.com/", "https://www.amazon.in/", "https://en.wikipedia.org/wiki/Island", "https://www.instagram.com/", "https://x.com/" })
        {
            var result = await previews.GetAsync(site);
            Log.Information("Link preview self-test: {Site} title {Title}, picture {Picture}, otherwise {Why}", new Uri(site).Host, result?.Preview.Title is null ? "none" : "found", result?.Image is not null, previews.Why(site) ?? "-");
        }

        var local = await previews.GetAsync("http://192.168.1.1/");
        Log.Information("Link preview self-test: example.com title {Plain} ({Ms} ms), github.com title {Rich} with picture {Picture}, router address refused {Refused}",
            plain?.Preview.Title ?? "none", plainMs, rich?.Preview.Title is null ? "none" : "found", rich?.Image is not null, local is null);
    }

    /// <summary>Dev: moves snip to Ctrl+Alt+Shift+X and back, and checks that HP's Ctrl+Alt+S reads as taken.</summary>
    public async Task ShortcutsSelfTestAsync()
    {
        var settings = Services.GetRequiredService<ISettingsService>();
        var hotkeys = Services.GetRequiredService<GlobalHotkeys>();
        var registry = Services.GetRequiredService<ICapabilityRegistry>();
        var before = settings.Current.Shortcuts;
        settings.Update(s => s with { Shortcuts = new Islet.Core.Settings.ShortcutSettings { Chords = new Dictionary<string, string>(s.Shortcuts.Chords) { ["shortcut.snip"] = "Ctrl+Alt+Shift+X" } } });
        await RegisterShortcutsAsync();
        var moved = registry.Get("shortcut.snip")?.Reason;
        var oldFree = await hotkeys.IsFreeAsync(Islet.Core.Input.KeyChord.Parse("Ctrl+Alt+X"));
        var hpFree = await hotkeys.IsFreeAsync(Islet.Core.Input.KeyChord.Parse("Ctrl+Alt+S"));
        settings.Update(s => s with { Shortcuts = before });
        await RegisterShortcutsAsync();
        Log.Information("Shortcuts self-test: moved -> {Moved}; old chord free while moved {OldFree}; Ctrl+Alt+S free {HpFree}; restored -> {Restored}",
            moved, oldFree, hpFree, registry.Get("shortcut.snip")?.Reason);
    }

    /// <summary>ANL-01: the Claude usage window (from the Agents tab's usage line).</summary>
    public void OpenUsage() => Islet.App.Agents.ClaudeUsageWindow.Open(Services.GetRequiredService<Islet.App.Agents.UsageTracker>());

    /// <summary>Dev: logs today's and the week's Claude Code totals (numbers only).</summary>
    public void UsageReport()
    {
        var tracker = Services.GetRequiredService<Islet.App.Agents.UsageTracker>();
        if (tracker.Summary is not { } s)
        {
            Log.Information("Usage report: not read yet");
            return;
        }

        Log.Information("Usage report: today {Today} tokens {TodayCost}; 7 days {Week} tokens {WeekCost}; {Models} model(s), {Projects} project(s); unpriced today {Unpriced}",
            Islet.Core.Agents.Usage.UsageSummary.Tokens(s.Today.Tokens), Islet.Core.Agents.Usage.UsageSummary.Money(s.Today.Cost),
            Islet.Core.Agents.Usage.UsageSummary.Tokens(s.Week.Tokens), Islet.Core.Agents.Usage.UsageSummary.Money(s.Week.Cost), s.ByModel.Count, s.ByProject.Count, s.Today.Unpriced);
    }

    /// <summary>TLS-18: the voice memos window (record, play, rename, delete).</summary>
    public void ToggleMemos() =>
        Islet.App.Tools.MemosWindow.Toggle(Services.GetRequiredService<Islet.App.Tools.VoiceMemoService>(), Services.GetRequiredService<Islet.App.Island.IslandController>().Palette);

    private void FromIsland(Action action)
    {
        Services.GetRequiredService<Islet.App.Island.IslandController>().CloseAll();
        var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            action();
        };
        wait.Start();
    }

    /// <summary>Developer menu: keep awake for a while (null: off).</summary>
    public void KeepAwakeFor(TimeSpan? duration)
    {
        var awake = Services.GetRequiredService<Islet.App.Tools.KeepAwakeService>();
        if (duration is { } d)
        {
            awake.Start(d);
        }
        else
        {
            awake.Stop();
        }
    }

    public void StartOcr() => StartSnip(Islet.App.Capture.SnipMode.Region, image => _ = Services.GetRequiredService<Islet.App.Capture.OcrService>().ReadAndCopyAsync(image));

    /// <summary>Developer menu: OCR of a rendered test line; logs only whether it read back right.</summary>
    public static async Task OcrSelfTestAsync()
    {
        const string line = "Islet reads this sentence 2026";
        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new Rect(0, 0, 560, 60));
            dc.DrawText(new System.Windows.Media.FormattedText(line, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new System.Windows.Media.Typeface("Segoe UI"), 26, System.Windows.Media.Brushes.Black, 1.0), new Point(12, 12));
        }

        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(560, 60, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[560 * 60 * 4];
        bitmap.CopyPixels(pixels, 560 * 4, 0);
        var read = await Islet.Platform.Capture.TextRecognizer.ReadAsync(new Islet.Core.Capture.CapturedImage(560, 60, pixels));
        Log.Information("OCR self-test: {Result}", read is null ? "OCR unavailable" : read.Trim() == line ? "read back exactly" : $"read back differently ({read.Trim().Length} chars)");
    }

    private Islet.App.Capture.SnipSession? _snip;

    /// <summary>TLS-08: Ctrl+Alt+X. Freezes the screens and lets the owner pick; the pick is saved and copied.</summary>
    public Islet.App.Capture.SnipSession? StartSnip(Islet.App.Capture.SnipMode mode = Islet.App.Capture.SnipMode.Region, Action<Islet.Core.Capture.CapturedImage>? use = null)
    {
        if (_snip is not null)
        {
            return _snip;
        }

        _snip = Islet.App.Capture.SnipSession.Start(mode, image =>
        {
            _snip = null;
            if (image is not null && use is not null)
            {
                use(image);
            }
            else if (image is not null)
            {
                // Saved and copied at once (a quick snip-and-paste), and open to annotate.
                var capture = Services.GetRequiredService<Islet.App.Capture.CaptureService>();
                capture.Save(image, Islet.Core.Capture.CaptureKind.Region);
                OpenEditor(image);
            }
        });
        return _snip;
    }

    private Islet.App.ClipHistory.ClipboardWindow? _clipboard;

    /// <summary>Developer menu: what Enter on the history's row <paramref name="index"/> does.</summary>
    public void RestoreClipboardItem(int index)
    {
        var clipboard = Services.GetRequiredService<Islet.App.ClipHistory.ClipboardService>();
        if (index < clipboard.Items.Count)
        {
            clipboard.Restore(clipboard.Items[index]);
        }
    }

    /// <summary>TLS-02: Ctrl+Alt+V. Opens the history under the island; a second press closes it.</summary>
    public void ToggleClipboard()
    {
        if (_clipboard is { } open)
        {
            open.Close();
            return;
        }

        var island = Services.GetRequiredService<Islet.App.Island.IslandController>();
        var previews = Services.GetRequiredService<Islet.Core.Settings.ISettingsService>().Current.Clipboard.LinkPreviews ? Services.GetRequiredService<Islet.App.ClipHistory.LinkPreviewService>() : null;
        var window = new Islet.App.ClipHistory.ClipboardWindow(Services.GetRequiredService<Islet.App.ClipHistory.ClipboardService>(), island.Palette, Islet.Platform.Windows.Focus.Foreground(), previews);
        if (island.CardAnchor() is var (display, edge, extent))
        {
            (window.Left, window.Top) = Islet.Core.Agents.CardPlacement.For(display, edge, extent);
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        window.Closed += (_, _) => _clipboard = null;
        _clipboard = window;
        window.Show();
    }

    public void ShowSettings(Type page)
    {
        ShowSettings();
        _settingsWindow?.ShowPage(page);
    }

    public void ShowSettings()
    {
        if (_quitting || CrashHandler.IsCrashing)
        {
            return;
        }

        if (_settingsWindow is null)
        {
            _settingsWindow = ActivatorUtilities.CreateInstance<SettingsWindow>(Services, Services);
            _settingsWindow.Closed += (_, _) =>
            {
                _ = ReleaseClosedWindowAsync(new WeakReference(_settingsWindow));
                _settingsWindow = null;
            };
            _settingsWindow.Show();
            Log.Information("Settings window opened");
            return;
        }

        if (_settingsWindow.WindowState == WindowState.Minimized)
        {
            _settingsWindow.WindowState = WindowState.Normal;
        }

        _settingsWindow.Activate();
    }

    /// <summary>Ctrl+Alt+I: open or close the island (shows it first if hidden).</summary>
    public void ToggleIsland()
    {
        if (CrashHandler.IsCrashing || _quitting)
        {
            return;
        }

        Services.GetRequiredService<IslandController>().ToggleFromShortcut();
    }

    /// <summary>Tray: show or hide the island (remembered across restarts).</summary>
    public void ToggleIslandVisible()
    {
        if (CrashHandler.IsCrashing || _quitting)
        {
            return;
        }

        Services.GetRequiredService<IslandController>().ToggleVisible();
    }

    public bool IsIslandVisible => _host?.Services.GetService<ISettingsService>()?.Current.Island.Visible ?? false;

    public void ToggleHud()
    {
        if (CrashHandler.IsCrashing)
        {
            return;
        }

        if (_hud is { IsVisible: true })
        {
            _hud.Close();
            return;
        }

        _hud = ActivatorUtilities.CreateInstance<HudWindow>(Services);
        _hud.Closed += (_, _) => _hud = null;
        _hud.Show();
    }

    public void CrashNow() => throw new InvalidOperationException("Crash now (developer menu)");

    private int _testActivity;

    public void PostTestActivity(Islet.Core.Activities.ActivityPriority priority)
    {
        var (title, subtitle, glyph, color) = priority switch
        {
            Islet.Core.Activities.ActivityPriority.Critical => ("Battery at 5%", "Plug in now", "\uE850", "#FF4D4F"),
            Islet.Core.Activities.ActivityPriority.High => ("Build failed", "2 errors", "\uE7BA", "#FFB020"),
            Islet.Core.Activities.ActivityPriority.Normal => ("Download complete", "report.pdf", "\uE896", "#34C77B"),
            Islet.Core.Activities.ActivityPriority.Low => ("Backup finished", null, "\uE73E", null),
            _ => ("Timer", "04:59", "\uE916", null),
        };
        var id = $"dev-{++_testActivity}";
        Services.GetRequiredService<Islet.Core.Activities.IActivityEngine>().Post(new Islet.Core.Activities.ActivityRequest(
            id, "developer", priority, title, subtitle, glyph, color,
            Duration: priority == Islet.Core.Activities.ActivityPriority.Ambient ? TimeSpan.FromSeconds(20) : TimeSpan.FromSeconds(6)));
        Log.Information("Developer activity posted: {Priority}", priority);
    }

    public async Task QuitAsync()
    {
        if (_quitting)
        {
            return;
        }

        _quitting = true;
        CrashHandler.IsQuitting = true;
        Log.Information("Quitting");
        await _lifetime.CancelAsync();
        _hud?.Close();
        _settingsWindow?.Close();
        if (_host is not null)
        {
            await _host.StopAsync(TimeSpan.FromSeconds(5));

            // Synchronous on purpose: services that own WPF objects must be disposed on the UI thread.
            _host.Dispose();
        }

        await Log.CloseAndFlushAsync();
        Shutdown();
    }

    // Event handler (async void allowed).
    private async void OnInstanceCommand(InstanceCommand command)
    {
        // The crash prompt's modal loop still pumps messages; a crashing app does nothing else.
        if (CrashHandler.IsCrashing)
        {
            return;
        }

        Log.Information("Command from a second launch: {Command}", command);
        switch (command)
        {
            case InstanceCommand.Quit:
                await QuitAsync();
                break;
            case InstanceCommand.ShowSettings:
                ShowSettings();
                break;
            case InstanceCommand.ShowAgentSettings:
                ShowSettings();
                _settingsWindow?.ShowPage(typeof(Settings.Pages.AgentsPage));
                break;
            case InstanceCommand.ShowPetSettings:
                ShowSettings();
                _settingsWindow?.ShowPage(typeof(Settings.Pages.PetPage));
                break;
            case InstanceCommand.ShowControlsSettings:
                ShowSettings();
                _settingsWindow?.ShowPage(typeof(Settings.Pages.ControlsPage));
                break;
            case InstanceCommand.ShowStatusSettings:
                ShowSettings();
                _settingsWindow?.ShowPage(typeof(Settings.Pages.StatusPage));
                break;
            case InstanceCommand.ShowHistorySettings:
                ShowSettings(typeof(Settings.Pages.HistoryPage));
                break;
            case InstanceCommand.ShowCalendarSettings:
                ShowSettings(typeof(Settings.Pages.CalendarPage));
                break;
            case InstanceCommand.ShowNotificationSettings:
                ShowSettings(typeof(Settings.Pages.NotificationsPage));
                break;
            case InstanceCommand.FindPet:
                FindPet();
                break;
            case InstanceCommand.DevAction when AppInfo.IsDebugBuild:
                RunDevAction();
                break;
            case InstanceCommand.DevCrash when AppInfo.IsDebugBuild:
                CrashNow();
                break;
            default:
                break;
        }
    }

    private void PruneAgentHistory(int days)
    {
        try
        {
            var removed = Services.GetRequiredService<Islet.Core.Agents.AgentHistory>().Prune(days)
                + Services.GetRequiredService<Islet.Core.History.ActivityHistory>().Prune(days);
            Log.Debug("History: {Removed} lines older than {Days} days removed", removed, days);
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            Log.Warning(ex, "Agent history prune failed");
        }
    }

    /// <summary>
    /// ISL-17 / CUS-11: the global shortcuts with the owner's chords (Settings → Shortcuts). A conflict
    /// becomes a capability row with the fix, never a crash. Called again whenever the owner changes one.
    /// </summary>
    public async Task RegisterShortcutsAsync()
    {
        var hotkeys = Services.GetRequiredService<GlobalHotkeys>();
        var registry = Services.GetRequiredService<ICapabilityRegistry>();
        var actions = new Dictionary<string, Action>(StringComparer.Ordinal)
        {
            ["shortcut.toggle-island"] = ToggleIsland,
            ["shortcut.find-pet"] = FindPet,
            ["shortcut.clipboard"] = ToggleClipboard,
            ["shortcut.snip"] = () => StartSnip(),
            ["shortcut.ocr"] = StartOcr,
            ["shortcut.color"] = () => Services.GetRequiredService<Islet.App.Tools.ColorPickerService>().Start(),
            ["shortcut.draw"] = () => Services.GetRequiredService<Islet.App.Tools.DrawSession>().Toggle(),
            ["shortcut.keep-awake"] = () => Services.GetRequiredService<Islet.App.Tools.KeepAwakeService>().Toggle(),
            ["shortcut.launcher"] = OpenLauncher,
            ["shortcut.hud"] = ToggleHud,
        };
        await hotkeys.UnregisterAllAsync();
        var chosen = Services.GetRequiredService<ISettingsService>().Current.Shortcuts.Chords;
        foreach (var shortcut in Islet.Core.Input.Shortcuts.All)
        {
            if ((shortcut.DeveloperOnly && !AppInfo.IsDebugBuild) || !actions.TryGetValue(shortcut.Id, out var action))
            {
                continue;
            }

            var name = $"Shortcut: {shortcut.Label}";
            if (Islet.Core.Input.Shortcuts.Effective(shortcut, chosen) is not { } chord)
            {
                registry.Set(new Capability(shortcut.Id, name, CapabilityState.Unavailable, "Turned off in Settings → Shortcuts"));
                continue;
            }

            // Hotkeys fire on the hook thread; hand the work to the UI thread and return at once.
            var result = await hotkeys.RegisterAsync(shortcut.Id, chord, () => Dispatcher.BeginInvoke(action));
            registry.Set(result.Registered
                ? new Capability(shortcut.Id, name, CapabilityState.Available, $"{chord} is ready")
                : new Capability(shortcut.Id, name, CapabilityState.Unavailable, result.Problem));
        }
    }

    private async Task ProbeCapabilitiesAsync(CancellationToken cancellationToken)
    {
        try
        {
            var registry = Services.GetRequiredService<ICapabilityRegistry>();
            await registry.ProbeAllAsync(Services.GetServices<ICapabilityProbe>(), cancellationToken);
            Log.Information("Capabilities checked: {Available} of {Total} available", registry.All.Count(c => c.IsAvailable), registry.All.Count);
        }
        catch (OperationCanceledException)
        {
            // Quitting.
        }
    }

    /// <summary>
    /// Lazy windows give their memory back after closing (SPEC §6). An idle tray app allocates too
    /// little to trigger a GC by itself, and WPF can hold a closed window briefly (last mouse-over or
    /// focus element), so collect a few times until the window is gone.
    /// </summary>
    private static async Task ReleaseClosedWindowAsync(WeakReference closed)
    {
        foreach (var wait in (int[])[2, 8, 20])
        {
            await Task.Delay(TimeSpan.FromSeconds(wait));
            await Task.Run(() =>
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            });
            if (!closed.IsAlive)
            {
                Log.Debug("Closed window collected");
                return;
            }
        }

        Log.Warning("A closed window is still in memory after 30 s; it may be leaking");
    }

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
