using Islet.App.Controls;
using Islet.App.Pet;
using Islet.App.Shell;
using Islet.Core.Activities;
using Islet.Core.Pet;
using Microsoft.Extensions.Logging;

namespace Islet.App.Developer;

/// <summary>One developer-menu entry. Group null = top level of the Developer menu.</summary>
public sealed record DeveloperAction(string Id, string? Group, string Label, Action Run);

/// <summary>
/// SPEC §3.3 developer tools (DEBUG builds): the single list behind the tray's Developer menu and
/// the <c>--dev &lt;id&gt;</c> switch, so scripts exercise exactly what the menu items run.
/// </summary>
public sealed class DeveloperActions(IShell shell, PetController pet, PetReactions reactions, PowerControls power, IActivityEngine activities, Islet.App.Island.IslandController island, Islet.App.SystemStatus.SystemSampler sampler, Islet.Core.Settings.ISettingsService settings, Islet.App.SystemStatus.DashboardService dashboard, Islet.App.SystemStatus.SensorHelper sensors, Islet.App.Calendar.CalendarService calendar, Islet.App.Timers.TimerService timers, Islet.App.Notifications.NotificationSounds sounds, ILogger<DeveloperActions> logger)
{
    public const string HudId = "hud";

    public IReadOnlyList<DeveloperAction> All { get; } = Build(shell, pet, reactions, power, activities, island, sampler, settings, dashboard, sensors, calendar, timers, sounds, logger);

    public bool Run(string id)
    {
        var action = All.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
        action?.Run();
        return action is not null;
    }

    private static async Task AddHolidaysAsync(Islet.App.Calendar.CalendarService calendar, ILogger logger)
    {
        // A public feed, so it's fine in a developer action; real feeds are added in settings.
        var problem = await calendar.AddFeedAsync("Indian holidays", "https://calendar.google.com/calendar/ical/en.indian%23holiday%40group.v.calendar.google.com/public/basic.ics").ConfigureAwait(true);
        logger.LogInformation("Calendar add (developer): {Result}", problem ?? "added");
    }

    // Counts only: event titles are the owner's data and stay out of the log.
    private static async Task LogCalendarAsync(Islet.App.Calendar.CalendarService calendar, ILogger logger)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var start = Islet.Core.Calendar.AgendaItem.Midnight(today, Islet.App.Calendar.CalendarService.Zone);
        var day = await calendar.RangeAsync(start, start.AddDays(1)).ConfigureAwait(true);
        var month = await calendar.RangeAsync(start.AddDays(-today.Day + 1), start.AddDays(-today.Day + 1).AddMonths(1)).ConfigureAwait(true);
        var year = await calendar.RangeAsync(start, start.AddYears(1)).ConfigureAwait(true);
        logger.LogInformation(
            "Calendar: {Feeds} feeds ({Status}); today {Today} ({Joins} with Join), this month {Month}, next 12 months {Year} ({AllDay} all-day)",
            calendar.Feeds.Count,
            string.Join(", ", calendar.Feeds.Select(f => $"{f.Name}: {(calendar.Status(f.Id) is { } st ? st.Problem ?? $"fetched {st.FetchedAt?.ToLocalTime():HH:mm}" : "not fetched")}")),
            day.Count, day.Count(i => i.Join is not null), month.Count, year.Count, year.Count(i => i.AllDay));
    }

    private static async Task SoundsDemoAsync(Islet.App.Notifications.NotificationSounds sounds)
    {
        foreach (var name in Islet.Core.Notifications.NotificationPolicy.BundledSounds)
        {
            sounds.Play(name, 80);
            await Task.Delay(1400).ConfigureAwait(true);
        }
    }

    // SYS-15 exit check: ten open/close cycles must leave private memory within 10 MB of where it started.
    private static async Task CycleDashboardAsync(Islet.App.SystemStatus.DashboardService dashboard, ILogger logger)
    {
        static long Settle()
        {
            // Aggressive also hands freed GC segments back to Windows, so private bytes show what is really kept.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            return self.PrivateMemorySize64;
        }

        dashboard.Close();
        await Task.Delay(500).ConfigureAwait(true);
        var before = Settle();
        var managedBefore = GC.GetTotalMemory(forceFullCollection: true);
        var windows = new List<WeakReference>();
        for (var i = 0; i < 10; i++)
        {
            dashboard.Open();
            windows.Add(new WeakReference(dashboard.Window));
            await Task.Delay(700).ConfigureAwait(true);
            dashboard.Close();
            await Task.Delay(300).ConfigureAwait(true);
        }

        await Task.Delay(1000).ConfigureAwait(true);
        var after = Settle();
        var managedAfter = GC.GetTotalMemory(forceFullCollection: true);
        logger.LogInformation(
            "Dashboard cycle: private {Before:0.0} MB before, {After:0.0} MB after 10 opens ({Delta:+0.0;-0.0} MB); managed {ManagedDelta:+0.00;-0.00} MB; windows still alive {Alive}/10",
            before / 1048576.0, after / 1048576.0, (after - before) / 1048576.0, (managedAfter - managedBefore) / 1048576.0, windows.Count(w => w.IsAlive));
    }

    // NFR memory budget: private bytes before and after a full collection, the managed heap, and the
    // biggest native modules (names only), so a jump can be traced to what was loaded.
    private static void MemoryReport(ILogger logger)
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var before = self.PrivateMemorySize64;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        self.Refresh();
        var modules = self.Modules.Cast<System.Diagnostics.ProcessModule>().ToList();
        var top = string.Join(", ", modules.OrderByDescending(m => m.ModuleMemorySize).Take(10).Select(m => $"{m.ModuleName} {m.ModuleMemorySize / 1048576.0:0.0}"));
        logger.LogInformation(
            "Memory: private {Before:0.0} MB, {After:0.0} MB after a full collection; managed heap {Managed:0.0} MB; {Count} modules, {Images:0.0} MB of images; largest: {Top}",
            before / 1048576.0, self.PrivateMemorySize64 / 1048576.0, GC.GetTotalMemory(false) / 1048576.0, modules.Count, modules.Sum(m => (long)m.ModuleMemorySize) / 1048576.0, top);
    }

    private static List<DeveloperAction> Build(IShell shell, PetController pet, PetReactions reactions, PowerControls power, IActivityEngine activities, Islet.App.Island.IslandController island, Islet.App.SystemStatus.SystemSampler sampler, Islet.Core.Settings.ISettingsService settings, Islet.App.SystemStatus.DashboardService dashboard, Islet.App.SystemStatus.SensorHelper sensors, Islet.App.Calendar.CalendarService calendar, Islet.App.Timers.TimerService timers, Islet.App.Notifications.NotificationSounds sounds, ILogger<DeveloperActions> logger)
    {
        var all = new List<DeveloperAction> { new(HudId, null, "Show HUD", shell.ToggleHud) };
        foreach (var priority in new[] { ActivityPriority.Critical, ActivityPriority.High, ActivityPriority.Normal, ActivityPriority.Low, ActivityPriority.Ambient })
        {
            all.Add(new($"post-{priority.ToString().ToLowerInvariant()}", "Post activity", priority.ToString(), () => shell.PostTestActivity(priority)));
        }

        foreach (var mood in Enum.GetValues<PetMood>())
        {
            all.Add(new($"pet-mood-{mood.ToString().ToLowerInvariant()}", "Pet mood", mood.ToString(), () => pet.ForceMood(mood)));
        }

        foreach (var (id, label, reading) in new (string, string, BatteryReading)[]
        {
            ("battery-15", "15%, on battery", new(15, false)),
            ("battery-4", "4%, on battery", new(4, false)),
            ("battery-plugged", "Plugged in", new(40, true)),
            ("battery-full", "Full", new(100, true)),
        })
        {
            all.Add(new(id, "Fake battery", label, () =>
            {
                reactions.FakeBattery(reading);
                power.Fake(reading);
            }));
        }

        // The same island items the Controls services post, so the island and the pet react as for real.
        foreach (var (id, label, activity) in new (string, string, ActivityRequest)[]
        {
            ("event-headphones-on", "Headphones connected", new(PetActivityReactions.HeadphonesId, "controls", ActivityPriority.Normal, "Headphones connected", "Test buds", "\uE7F6", "#2FD3C0", TimeSpan.FromSeconds(3), CoalesceKey: PetActivityReactions.HeadphonesId)),
            ("event-headphones-off", "Headphones disconnected", new(PetActivityReactions.HeadphonesId, "controls", ActivityPriority.Normal, "Headphones disconnected", "Now playing on Speakers", "\uE7F6", "#FFB020", TimeSpan.FromSeconds(3.5), CoalesceKey: PetActivityReactions.HeadphonesId)),
            ("event-usb-in", "USB drive connected", new(PetActivityReactions.UsbId + ".Test drive", "usb", ActivityPriority.Normal, "Test drive connected", "USB drive", "\uE88E", "#2FD3C0", TimeSpan.FromSeconds(3))),
            ("event-usb-out", "USB drive removed", new(PetActivityReactions.UsbId + ".Test drive", "usb", ActivityPriority.Normal, "Test drive removed", null, "\uE88E", null, TimeSpan.FromSeconds(3))),
            ("event-offline", "Offline", new(PetActivityReactions.NetworkId, "network", ActivityPriority.Normal, "You're offline", null, "\uEB5E", "#FFB020", TimeSpan.FromSeconds(3))),
            ("event-online", "Back online", new(PetActivityReactions.NetworkId, "network", ActivityPriority.Low, "Back online", "Wi-Fi · Test", "\uE701", null, TimeSpan.FromSeconds(3))),
        })
        {
            all.Add(new(id, "Fake device event", label, () => activities.Post(activity)));
        }

        // The prototype's banner rows, as their producers post them (battery: the Fake battery group).
        foreach (var (id, label, activity) in new (string, string, ActivityRequest)[]
        {
            ("banner-agent-done", "Agent done", new(Islet.App.Agents.AgentHub.ActivityPrefix + "dev", "agent", ActivityPriority.Normal, "Done · docs-site", "Claude finished.", "", ActivityBanner.Green, TimeSpan.FromSeconds(4), Banner: new(BannerKind.AgentDone, "docs-site", "Done", "4m 12s"))),
            ("banner-tool-failed", "Tool failed", new(Islet.App.Agents.AgentHub.ActivityPrefix + "dev", "agent", ActivityPriority.High, "Bash failed · api-server", "exit code 1", "", ActivityBanner.Red, TimeSpan.FromSeconds(4), Banner: new(BannerKind.AgentFailed, "api-server", "Bash failed", "Open"))),
            ("banner-volume", "Volume 60%", new("volume", "volume", ActivityPriority.High, "Volume 60%", null, "", null, TimeSpan.FromSeconds(3), CoalesceKey: "volume", Banner: new(BannerKind.Volume, "Volume", Trailing: "60", Level: 0.6))),
            ("banner-track", "New track", new("music.nowplaying", "music", ActivityPriority.Normal, "Midnight Drive", "Test artist", "", "#7FA2FF", TimeSpan.FromSeconds(4), Banner: new(BannerKind.NowPlaying, "Midnight Drive", "Test artist"))),
        })
        {
            all.Add(new(id, "Island banner", label, () => activities.Post(activity)));
        }

        foreach (var mode in new[] { "music", "agents", "controls", "status", "pet", "calendar", "tools", "shelf" })
        {
            all.Add(new($"open-{mode}", "Open island on", mode, () => island.Open(mode, pin: true)));
        }

        all.Add(new("close-island", "Open island on", "Close (unpin)", island.CloseAll));

        // SYS-01..09: sample for 3 s and log the readings, to compare with Task Manager.
        all.Add(new("status-sample", null, "Log a system sample", () =>
        {
            sampler.WantTemperatures("developer", true);
            sampler.Demand("developer", TimeSpan.FromSeconds(1));
            _ = Task.Delay(TimeSpan.FromSeconds(3.2)).ContinueWith(_ => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                sampler.Demand("developer", null);
                sampler.WantTemperatures("developer", false);
                if (sampler.Latest is { } s)
                {
                    logger.LogInformation(
                        "Sample: CPU {Cpu:0.0}%, GPU {Gpu} ({GpuHeat}), RAM {Ram:0.0}% ({Used}/{Total}), up {Up}, down {Down}, disk {Disk}, cores [{Cores}], drives [{Drives}]",
                        s.CpuPercent, s.GpuPercent is { } g ? $"{g:0.0}%" : "n/a", s.GpuCelsius is { } gc ? $"{gc:0} C, fan {(s.GpuFanRpm is { } rpm ? $"{rpm} rpm" : "none")}" : s.GpuAsleep ? "asleep" : "no temperature", s.MemoryPercent, Islet.Core.SystemStatus.Metrics.Size(s.MemoryUsedBytes), Islet.Core.SystemStatus.Metrics.Size(s.MemoryTotalBytes),
                        Islet.Core.SystemStatus.Metrics.Rate(s.UploadBytesPerSecond), Islet.Core.SystemStatus.Metrics.Rate(s.DownloadBytesPerSecond), s.DiskBusyPercent is { } d ? $"{d:0.0}%" : "n/a",
                        string.Join(" ", s.CorePercents.Select(c => c.ToString("0", System.Globalization.CultureInfo.InvariantCulture))),
                        string.Join(", ", s.Drives.Select(x => $"{x.Name} {x.UsedPercent:0}% of {Islet.Core.SystemStatus.Metrics.Size(x.TotalBytes)}")));
                }
            }), TaskScheduler.Default);
        }));

        all.Add(new("compact-on", "Readings beside the pill", "CPU and memory", () => settings.Update(s => s with { Status = s.Status with { CompactFirst = "cpu", CompactSecond = "ram" } })));
        all.Add(new("compact-off", "Readings beside the pill", "None", () => settings.Update(s => s with { Status = s.Status with { CompactFirst = null, CompactSecond = null } })));
        all.Add(new("open-dashboard", "System dashboard", "Open", dashboard.Open));
        all.Add(new("close-dashboard", "System dashboard", "Close", dashboard.Close));
        all.Add(new("dashboard-cycle", "System dashboard", "Open and close 10 times", () => _ = CycleDashboardAsync(dashboard, logger)));
        all.Add(new("sensor-helper", "Sensor Helper", "Start (asks Windows for permission)", () => sensors.Start()));
        all.Add(new("sensor-helper-plain", "Sensor Helper", "Start without elevation (pipe check)", () => sensors.Start(elevate: false)));
        all.Add(new("calendar-add-holidays", "Calendar", "Add a public feed (Indian holidays)", () => _ = AddHolidaysAsync(calendar, logger)));
        all.Add(new("calendar-local-soon", "Calendar", "Add a meeting in 31 minutes", () =>
        {
            var start = DateTimeOffset.Now.AddMinutes(31);
            calendar.AddLocal(new Islet.Core.Calendar.LocalEvent("dev-soon", "Test meeting", start, start.AddMinutes(30), false, "https://meet.google.com/abc-defg-hij"));
        }));
        all.Add(new("calendar-local-clear", "Calendar", "Remove the test meeting", () => calendar.RemoveLocal("dev-soon")));
        all.Add(new("calendar-refresh", "Calendar", "Refresh now", () => _ = calendar.RefreshAsync()));
        all.Add(new("calendar-log", "Calendar", "Log the agenda counts", () => _ = LogCalendarAsync(calendar, logger)));
        all.Add(new("timer-10s", "Timers", "Start a 10 second timer", () => timers.StartTimer(TimeSpan.FromSeconds(10), "Test timer")));
        all.Add(new("timer-1m", "Timers", "Start a 1 minute timer", () => timers.StartTimer(TimeSpan.FromMinutes(1))));
        all.Add(new("timer-5m", "Timers", "Start a 5 minute timer", () => timers.StartTimer(TimeSpan.FromMinutes(5))));
        all.Add(new("stopwatch", "Timers", "Start or stop the stopwatch", timers.ToggleStopwatch));
        all.Add(new("timers-clear", "Timers", "Cancel all timers", () =>
        {
            foreach (var timer in timers.State.Timers.ToList())
            {
                timers.Cancel(timer.Id);
            }

            timers.ResetStopwatch();
        }));
        all.Add(new("sounds-demo", "Notifications", "Play every bundled sound", () => _ = SoundsDemoAsync(sounds)));
        all.Add(new("quiet-now", "Notifications", "Quiet hours from now for an hour", () =>
        {
            var now = DateTime.Now;
            settings.Update(s => s with { Notifications = s.Notifications with { QuietHours = new Islet.Core.Notifications.QuietHours { Enabled = true, Start = now.AddMinutes(-1).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), End = now.AddHours(1).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) } } });
        }));
        all.Add(new("quiet-off", "Notifications", "Quiet hours off", () => settings.Update(s => s with { Notifications = s.Notifications with { QuietHours = new Islet.Core.Notifications.QuietHours() } })));
        all.Add(new("mute-test", "Notifications", "Mute banners containing \"nightly\"", () => settings.Update(s => s with { Notifications = s.Notifications with { MutedKeywords = [.. s.Notifications.MutedKeywords, "nightly"] } })));
        all.Add(new("mute-clear", "Notifications", "Clear muted keywords", () => settings.Update(s => s with { Notifications = s.Notifications with { MutedKeywords = [] } })));
        foreach (var mode in Enum.GetValues<Islet.Core.Notifications.IdleMessageMode>())
        {
            all.Add(new($"idle-{mode.ToString().ToLowerInvariant()}", "Idle message", mode.ToString(), () => settings.Update(s => s with
            {
                Notifications = s.Notifications with
                {
                    IdleMessage = s.Notifications.IdleMessage with { Mode = mode, GreetingName = "Siddhesh", CustomText = s.Notifications.IdleMessage.CustomText.Length > 0 ? s.Notifications.IdleMessage.CustomText : "Ship it" },
                },
            })));
        }

        // Every pose of the new Shin-chan, held 4 s, so each can be checked on the real taskbar.
        foreach (var pose in (string[])["idle", "walk", "dance", "music", "laptop", "charger", "droop", "shiver", "sweat", "scared", "tantrum", "sorry", "joy", "victory", "excited", "wave", "love", "laugh", "tongue", "kamen", "wiggle", "eating", "think", "sassy", "peek", "crouch", "jumpUp", "jump", "flowers", "dizzy", "dizzy2", "surprised", "yawn", "nap", "asleep", "sleep", "sit", "climb"])
        {
            all.Add(new($"pet-pose-{pose.ToLowerInvariant()}", "Pet pose", pose, () => pet.React(pose, 4)));
        }

        // Pet v2: each event in the trigger table, without the pointer or a real agent.
        all.Add(new("pet-pip", "Pet character", "Pip (for screenshots)", () => settings.Update(s => s with { Pet = s.Pet with { Character = Islet.Core.Pet.SpriteClips.Pip } })));
        all.Add(new("pet-shinchan", "Pet character", "Shin-chan", () => settings.Update(s => s with { Pet = s.Pet with { Character = Islet.Core.Pet.SpriteClips.ShinChan } })));
        all.Add(new("pet-click", "Pet event", "Click", () => pet.FakeTap(false)));
        all.Add(new("pet-double-click", "Pet event", "Double-click", () => pet.FakeTap(true)));
        all.Add(new("pet-sleep", "Pet event", "Fall asleep", () => pet.FakeSleep(true)));
        all.Add(new("pet-wake", "Pet event", "Wake up", () => pet.FakeSleep(false)));
        foreach (var (id, label, reaction) in new (string, string, PetReaction?)[]
        {
            ("pet-agent-done", "Agent done", PetPoses.ForAgent("Stop", null, null, false)),
            ("pet-agent-error", "Agent error", PetPoses.ForAgent("StopFailure", null, null, false)),
            ("pet-agent-asks", "Agent asks", PetPoses.ForAgent("PermissionRequest", "Bash", null, false)),
            ("pet-tool-failed", "Tool failed", PetPoses.ForAgent("PostToolUseFailure", "Bash", null, false)),
            ("pet-approved", "Decision approved", PetPoses.ForDecision("approved")),
            ("pet-denied", "Decision denied", PetPoses.ForDecision("denied")),
            ("pet-new-track", "New track", PetPoses.NewTrack),
            ("pet-loud", "Volume at 100%", PetPoses.LoudVolume),
            ("pet-peek", "Island peeks", PetPoses.IslandPeek),
        })
        {
            all.Add(new(id, "Pet event", label, () => reactions.Fake(reaction!.Value)));
        }

        all.Add(new("capture-screen", "Capture", "Screenshot of the screen under the pointer", () => ((App)System.Windows.Application.Current).Capture(Islet.Core.Capture.CaptureKind.Screen)));
        all.Add(new("capture-window", "Capture", "Screenshot of the active window", () => ((App)System.Windows.Application.Current).Capture(Islet.Core.Capture.CaptureKind.Window)));
        all.Add(new("capture-region", "Capture", "Screenshot of 400×300 px at the primary screen's top left", () => ((App)System.Windows.Application.Current).Capture(Islet.Core.Capture.CaptureKind.Region, new Islet.Core.Island.PixelRect(0, 0, 400, 300))));
        all.Add(new("awake-30", "Tools", "Keep awake for 30 minutes", () => ((App)System.Windows.Application.Current).KeepAwakeFor(TimeSpan.FromMinutes(30))));
        all.Add(new("awake-off", "Tools", "Keep awake: off", () => ((App)System.Windows.Application.Current).KeepAwakeFor(null)));
        all.Add(new("draw-selftest", "Tools", "Draw: open, one stroke, close", () => _ = ((App)System.Windows.Application.Current).DrawSelfTestAsync()));
        all.Add(new("launcher-selftest", "Tools", "Launcher: Ctrl+Alt+L path, find and open Notepad, close it (after 20 s idle)", () => _ = ((App)System.Windows.Application.Current).LauncherSelfTestAsync()));
        all.Add(new("shelf-samples", "Shelf", "Put three sample files on the shelf and open it", () => ((App)System.Windows.Application.Current).ShelfSamples()));
        all.Add(new("shelf-convert", "Shelf", "Convert the newest shelf image to WebP", () => _ = ((App)System.Windows.Application.Current).ShelfConvertAsync()));
        all.Add(new("shelf-media-prompt", "Shelf", "Open the convert row for the newest audio or video", () =>
        {
            island.Open("shelf", pin: true);
            var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            wait.Tick += (_, _) =>
            {
                wait.Stop();
                Islet.App.Island.Modes.ShelfView.Shown?.PromptConvert(i => Islet.Platform.Media.Ffmpeg.TargetsFor(i.Path).Any());
            };
            wait.Start();
        }));
        all.Add(new("memo-sample", "Tools", "Voice memos: add a 2 s tone as a memo (no microphone)", () => _ = App.MemoSampleAsync()));
        all.Add(new("memo-selftest", "Tools", "Voice memos: rename and delete the sample", () => ((App)System.Windows.Application.Current).MemoSelfTest()));
        all.Add(new("tools-rebuild-selftest", "Tools", "Tools tab: rebuild it as the Memo and Keep-awake tiles do", () =>
        {
            island.Open("tools", pin: true);
            var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            wait.Tick += (_, _) =>
            {
                wait.Stop();
                var view = Islet.App.Island.Modes.ToolsView.Shown;
                logger.LogInformation("Tools rebuild self-test: view {View}, {Children} parts after 3 full and 3 tile rebuilds", view is not null, view?.RebuildForTest() ?? 0);
                island.CloseAll();
            };
            wait.Start();
        }));
        all.Add(new("phone-receive", "Phone", "Phone: start a receive session (window, QR, PIN)", () => ((App)System.Windows.Application.Current).ReceiveFromPhone()));
        all.Add(new("phone-stop", "Phone", "Phone: stop the session", () => Islet.App.Phone.PhoneWindow.Shown?.Close()));
        all.Add(new("usage-snapshot", "Agents", "Open the Claude usage window and save it as islet-usage.png in TEMP", () =>
        {
            ((App)System.Windows.Application.Current).OpenUsage();
            var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            wait.Tick += (_, _) =>
            {
                wait.Stop();
                Islet.App.Agents.ClaudeUsageWindow.Shown?.SaveImage(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "islet-usage.png"));
            };
            wait.Start();
        }));
        all.Add(new("usage-open", "Agents", "Open the Claude usage window", () => ((App)System.Windows.Application.Current).OpenUsage()));
        all.Add(new("usage-report", "Agents", "Log Claude Code usage today and 7 days (totals only)", () => ((App)System.Windows.Application.Current).UsageReport()));
        all.Add(new("memory-report", null, "Log a memory report (private, managed, largest modules)", () => MemoryReport(logger)));
        all.Add(new("link-preview-selftest", "Clipboard", "Link previews: fetch two public pages, refuse a router address", () => _ = ((App)System.Windows.Application.Current).LinkPreviewSelfTestAsync()));
        all.Add(new("wallpaper-open", "Tools", "Wallpaper: open or close the picker", () => ((App)System.Windows.Application.Current).ToggleWallpaper()));
        all.Add(new("memos-open", "Tools", "Voice memos: open or close the window", () => ((App)System.Windows.Application.Current).ToggleMemos()));
        all.Add(new("shelf-clear", "Shelf", "Clear the shelf", () => ((App)System.Windows.Application.Current).ShelfClear()));
        all.Add(new("launcher-demo", "Tools", "Launcher: show the results for \"note\" (no keyboard taken)", () =>
        {
            island.Open("tools", pin: true);
            var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            wait.Tick += (_, _) =>
            {
                wait.Stop();
                Islet.App.Island.Modes.ToolsView.Shown?.SearchFor("note");
            };
            wait.Start();
        }));
        all.Add(new("launcher-open", "Tools", "Launcher: open it like Ctrl+Alt+L", () => ((App)System.Windows.Application.Current).OpenLauncher()));
        all.Add(new("tools-keyboard-selftest", "Tools", "Tools box: take the keyboard and give it back (after 20 s idle)", () => _ = ((App)System.Windows.Application.Current).ToolsKeyboardSelfTestAsync()));
        all.Add(new("pick-50-50", "Tools", "Colour picker: the pixel at 50,50", () => ((App)System.Windows.Application.Current).PickColorAt(50, 50)));
        all.Add(new("ocr-selftest", "Capture", "OCR: read a rendered line (logs match or not)", () => _ = App.OcrSelfTestAsync()));
        all.Add(new("ocr-rect", "Capture", "OCR: read 600×200 px at the top left, copy it", () => ((App)System.Windows.Application.Current).StartSnip(Islet.App.Capture.SnipMode.Region, image => _ = ((App)System.Windows.Application.Current).ReadText(image))?.FinishRegion(new Islet.Core.Island.PixelRect(0, 0, 600, 200))));
        all.Add(new("editor-demo", "Capture", "Editor: edit a capture by code and save it", () => ((App)System.Windows.Application.Current).EditorDemo()));
        all.Add(new("editor-close", "Capture", "Editor: close the demo", () => ((App)System.Windows.Application.Current).CloseEditorDemo()));
        all.Add(new("snip-start", "Capture", "Snip: open the overlay", () => ((App)System.Windows.Application.Current).StartSnip()));
        all.Add(new("snip-cancel", "Capture", "Snip: cancel", () => ((App)System.Windows.Application.Current).StartSnip()?.Cancel()));
        all.Add(new("snip-rect", "Capture", "Snip: 300×200 px at 100,100 at once", () => ((App)System.Windows.Application.Current).StartSnip()?.FinishRegion(new Islet.Core.Island.PixelRect(100, 100, 400, 300))));
        all.Add(new("snip-freeform", "Capture", "Snip: a triangle at once", () => ((App)System.Windows.Application.Current).StartSnip(Islet.App.Capture.SnipMode.Freeform)?.FinishFreeform([new(100, 400), new(400, 400), new(250, 150)])));
        all.Add(new("tabs-demo", "Settings", "Tabs: Tools first, Shelf hidden (tabs-reset undoes)", () =>
            settings.Update(s => s with { Island = s.Island with { ModuleOrder = ["tools", "agents", "music"], DisabledModules = [.. s.Island.DisabledModules.Append("shelf").Distinct()] } })));
        all.Add(new("tabs-reset", "Settings", "Tabs: default order, Shelf shown", () =>
            settings.Update(s => s with { Island = s.Island with { ModuleOrder = [], DisabledModules = [.. s.Island.DisabledModules.Where(m => m != "shelf")] } })));
        all.Add(new("island-settings", "Settings", "Open Settings → Island", () => ((App)System.Windows.Application.Current).ShowSettings(typeof(Islet.App.Settings.Pages.IslandPage))));
        all.Add(new("shortcuts-selftest", "Settings", "Shortcuts: move snip and back, check a taken chord", () => _ = ((App)System.Windows.Application.Current).ShortcutsSelfTestAsync()));
        all.Add(new("saver-always", "Power", "Battery saver: always on", () => ((App)System.Windows.Application.Current).DevPowerSaver(Islet.Core.Power.PowerSaverMode.Always)));
        all.Add(new("saver-auto", "Power", "Battery saver: auto", () => ((App)System.Windows.Application.Current).DevPowerSaver(Islet.Core.Power.PowerSaverMode.Auto)));
        all.Add(new("wipe-preview", "Data", "Log what a wipe would remove (removes nothing)", () => ((App)System.Windows.Application.Current).DevWipePreview()));
        all.Add(new("export-report", "Data", "Export a redacted error report to the temp folder", () => ((App)System.Windows.Application.Current).DevExportReport()));
        all.Add(new("backup-now", "Backups", "Take a manual backup and list them", () => ((App)System.Windows.Application.Current).DevBackupNow()));
        all.Add(new("general-settings", "Settings", "Open Settings → General", () => ((App)System.Windows.Application.Current).ShowSettings(typeof(Islet.App.Settings.Pages.GeneralPage))));
        all.Add(new("diagnostics-settings", "Settings", "Open Settings → Diagnostics", () => ((App)System.Windows.Application.Current).ShowSettings(typeof(Islet.App.Settings.Pages.DiagnosticsPage))));
        all.Add(new("backups-settings", "Settings", "Open Settings → Backups", () => ((App)System.Windows.Application.Current).ShowSettings(typeof(Islet.App.Settings.Pages.BackupsPage))));
        all.Add(new("shortcuts-settings", "Settings", "Open Settings → Shortcuts", () => ((App)System.Windows.Application.Current).ShowSettings(typeof(Islet.App.Settings.Pages.ShortcutsPage))));
        all.Add(new("clipboard-settings", "Clipboard", "Open Settings → Clipboard", () => ((App)System.Windows.Application.Current).ShowSettings(typeof(Islet.App.Settings.Pages.ClipboardPage))));
        for (var n = 0; n < 5; n++)
        {
            var index = n;
            all.Add(new($"clipboard-restore-{index}", "Clipboard", $"Put back item {index + 1}", () => ((App)System.Windows.Application.Current).RestoreClipboardItem(index)));
        }

        all.Add(new("clipboard-open", "Clipboard", "Open or close the history", () => ((App)System.Windows.Application.Current).ToggleClipboard()));
        all.Add(new("pet-hot", null, "Pet: hot CPU", reactions.FakeHot));
        all.Add(new("crash", null, "Crash now", shell.CrashNow));
        return all;
    }
}
