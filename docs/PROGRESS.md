# Progress

Current milestone: M11 — Agents v2 and analytics (Claude Code only), built; owner checks open (M4, M5, M7, M8, M9 too)
Current task: M11 owner checks, then explain and plan M12
MVP = M0 to M4

Working mode (owner, 2026-11-03): build on my own, verify each task myself (build, tests, screenshots), commit as Siddhesh Sakle with no Claude in commits. Since 2026-11-04 finished work is pushed to the private repo github.com/positromen/islet-desktop (main). Owner checks happen at milestone exits.

## Dev machine
Checked 2026-11-03.

| Item | Value |
|---|---|
| .NET SDKs | 10.0.403 (installed 2026-11-03 with winget), 9.0.308 |
| Git | 2.51.1.windows.1 |
| Windows | 11 Home Single Language, 26H2, build 26300 |
| CPU | AMD Ryzen 7 7840HS (8C/16T) |
| RAM | 15.3 GB |
| GPUs | AMD Radeon 780M (integrated) + NVIDIA GeForce RTX 4060 Laptop |
| Battery | Yes (laptop) |
| Monitors | 1 built-in, 1920×1080 at 125% (1536×864 DIP). External monitor occasionally |
| Claude Code | 2.1.317 |
| C++ build tools | VS 2022 Community with VC tools (needed for the NativeAOT CLI) |

## Milestones
- [x] M0 Foundations (2026-11-03)
- [x] M1 Island shell (2026-11-03; second-monitor and game checks pending with the owner)
- [x] M2 Music (2026-11-03; owner confirmed with real players)
- [x] M3 Agent hub v1 (Claude Code) (2026-11-03; owner confirmed live in the sandbox)
- [ ] M4 Pet v1 (Shin-chan; Pip selectable): 8 of 8 tasks done; owner's live checks pending
- [ ] M5 Command center: 8 of 8 tasks done; owner's live checks pending
- [x] M6 System status (2026-11-04; owner confirmed)
- [ ] M7 Calendar and notifications: built 2026-11-04; owner checks open
- [ ] M8 Tools I: built 2026-11-04; owner checks open
- [ ] M9 Tools II: built 2026-11-05 (TLS-18, 20 to 26; TLS-17 and 27 not built, owner's choice); owner checks open
- [x] M10 Phone link (2026-11-05; owner confirmed browser transfer; LocalSend skipped by the owner)
- [ ] M11 Agents v2 and analytics: built 2026-11-05 for Claude Code only (owner's choice); owner checks open
- [ ] M12 Pet v2: skipped by the owner (2026-11-05); earlier pet work stands
- [ ] M13 Customization and plugins: custom shortcuts, tab order and backups built in M14 (owner's choice); plugins, store, scripts and themes not built
- [ ] M14 Release hardening: built 2026-11-05 (8 of 8 tasks); owner checks open (publishing a release, the GitHub About box, removing the pet sprites before going public)

## Current milestone tasks
M0 (docs/plans/M0.md), all self-verified:
- [x] 1. Solution skeleton
- [x] 2. Signal bus and capability registry
- [x] 3. Settings service with atomic writes and migrations
- [x] 4. SQLite storage with migrations
- [x] 5. Host, DI, Serilog, single instance, crash handler, safe mode, scripts
- [x] 6. Tray, start with Windows, developer menu and HUD stub
- [x] 7. Settings window shell, diagnostics and network-use pages
- [x] 8. isletctl stub, exit demo and measurements

M1 (docs/plans/M1.md), self-verified:
- [x] 1. Spring animator and activity engine
- [x] 2. HookThread, global shortcuts, render loop tracking
- [x] 3. Island window and surface: three styles, themes, opacity
- [x] 4. States and motion: peek, expand, collapse, pin
- [x] 5. Modes, module toggles, mouse gestures
- [x] 6. Docking, multiple monitors, move and resize (+ ISL-19 AppBar, off by default)
- [x] 7. Fullscreen hide and maximized compaction
- [x] 8. Accent, island settings page, developer activities, exit demo

M7 (docs/plans/M7.md):
- [x] 1. Calendar core: ICS feeds, recurrence, cache: Ical.Net 5.2.4 expands RRULE, EXDATE and moved occurrences; Outlook's Windows zone names, UTC, floating and all-day times land in local time; cancelled dropped; runaway rules capped; Meet/Teams/Zoom Join links (https on their own domains only); feeds refreshed every 15 min, on network-back and resume (never offline), conditional requests, 5 MB cap; SQLite cache and local events (migration 5); addresses only in Credential Manager (checked: not in settings, logs or the database); real check: Google's public Indian-holidays ICS → 66 events in the next 12 months; developer actions calendar-add-holidays, calendar-local-soon, calendar-refresh, calendar-log
- [x] 2. Calendar mode in the island: Today page (agenda, the event under way highlighted, "until 10:57 · Google Meet", Join on meetings) and Month page (six weeks, weekday row, one dot per feed up to 3, today ringed; pressing a day lists its events, verified through UIA on Sun 8 Nov: Diwali and Naraka Chaturdasi); countdown beside the pill from 30 min before ("Test meeting in 21 min · Google Meet"), waking only when its text changes; new Ambient ranks (timer > countdown > music > readings > idle) so the countdown beats the live CPU/RAM readings (engine test); startup fetches a feed once, not twice; one shared rounded-button template for the island modes; screenshots checked. Owner check: Join on a real meeting
- [x] 3. Timers and stopwatch: quick 5/10/25 min, a custom length, up to 10 timers (pause/resume, +1 min, cancel) and a stopwatch with laps, on the Calendar mode's Timers page (all pressed through UIA); the soonest timer counts down beside the pill ("Test timer 0:08", top Ambient rank) with a 1 s tick only while something runs; done → High alert with amber glow and a sound, exactly on time (10 s timer rang at 10.0 s); the board is saved after every change (SQLite migration 6): a 1 min timer survived a kill and restart and rang on the minute, and one that ended while Islet was closed fired at the next start, marked "while closed"; the engine now logs only new activities (a running countdown no longer writes a line a second). Fixed in testing: rebuilding the page re-parented live elements and crashed (caught by the crash handler, then fixed and re-run). Not done: a global hotkey (later, with the shortcut settings); the alarm uses a Windows sound until task 5's sound player
- [x] 4. `isletctl notify` and the notify pipe API: `notify --title --body --icon --priority --sound --template` over the existing token-checked pipe (new message kind); plain text only, one line, title 80 and body 200 characters with an ellipsis; icons from a fixed list; low/normal/high only, never Critical (DECISIONS.md); templates in settings fill gaps, the message wins; real run: "Build done · All 551 tests pass" banner with the check icon and green glow, about 32 ms per call; exit 2 with usage on bad arguments, 1 with the reason on an unknown template, 0 in 12 ms and silent when Islet isn't running; the script's text is never logged (checked). One test failed once while Islet was starting at the same moment; two full reruns were green (not identified)
- [x] 5. Notification policy: filters, quiet hours, priorities, DND, sounds:
  - One pure NotificationPolicy, applied by a gate that IS the IActivityEngine every producer gets, so the rules cover them all with no producer changes.
  - Per source: on/off (Critical always passes), priority mapping (critical only by the owner's choice), sound and volume.
  - Keyword mute, case-insensitive, on title and subtitle.
  - Quiet hours, midnight-crossing, switch the engine into DND at the exact minute, alongside the Focus tile.
  - Ambient items and the volume and brightness OSDs are exempt.
  - Six original sounds made by scripts/make-sounds.py (sine tones; no third-party audio). The owner's own .wav ≤ 2 MB; volume by scaling 16-bit PCM (tested); one sound per banner, not per update.
  - Agent alerts, timers and notify now use named sounds through the gate instead of Windows sounds. Scripts may name only bundled sounds; only an owner rule can point at a file.
  - 33 new tests.
  - Live: a "Nightly…" banner was dropped by the muted keyword; quiet hours held a Normal banner and released it when they ended (screenshots); all six sounds played with no warnings.
  - Settings UI is task 8. Windows' own DND stays unreadable (FEASIBILITY, M5).
- [x] 6. Idle message slot: off by default; Greeting ("Good morning, Siddhesh": morning from 5, afternoon 12, evening 17, "Working late" from 22), Date ("Wed 4 Nov") or a custom line (one line, 40 characters); the lowest Ambient rank, so it yields to live readings, timers and the countdown (engine test and screenshot: under "CPU 10% · RAM 95%", then shown once readings were off); wakes only at greeting boundaries or midnight; 10 tests. Also fixed: two `--dev` launches at once lost one action (one shared file and an auto-reset event); each launch now queues its own file, and three at once all ran
- [x] 7. Unified activity history: banners recorded once each by the notification gate (SQLite migration 7: time, source, priority, title, never the subtitle), merged newest-first with the agent history (agent activity isn't recorded twice; Ambient items and OSDs not at all); one retention setting (Agents → Keep history); a History page in settings, searchable as you type, with source names people know (`--open-settings history`); live: a script banner and a timer alert appeared at the top ("Scripts (isletctl notify): Build done", "Timers: Test timer · time's up"), read through UIA; list rows now give screen readers a real sentence; 4 tests
- [x] 8. Settings pages, exit demo, measurements: Calendar page (secret iCal address checked, then kept only in Credential Manager, box cleared; feeds with status and Remove; meetings by hand with date, time, length and a Meet/Teams/Zoom link that gets Join; countdown lead) and Notifications page (per source: on/off, priority, sound incl. the owner's own .wav, volume, Test; muted words; quiet hours; idle message; script templates), `--open-settings calendar|notifications`, both pressed through UIA (meeting added and removed; USB toggled off and on and saved; Test played; a `deploy` template saved and used by `isletctl notify --template deploy`); secrets: a test that settings.json with feeds holds no address and a feed has nowhere to keep one, plus a search of every Islet file for the real feed address (none); measurements below

M6 (docs/plans/M6.md):
- [x] 1. Metrics sampler: CPU (GetSystemTimes), per-core and GPU (PDH wildcards; GPU = busiest engine summed over processes), RAM (GlobalMemoryStatusEx), network (GetIfTable2, physical interfaces), disk (PDH), fixed drives; shared sampler runs at the fastest demand and stops with none (SYS-18); checks: RAM 84.7% vs WMI 84.1%, C: 85% of 475.8 GB matches; CPU vs Task Manager is an owner check; Developer → Log a system sample
- [x] 2. Processes and apps: top 5 by CPU or memory from two snapshots (CPU time over elapsed × cores, grouped by name so a browser is one row; Idle/System left out); a CPU-burning child process reaches the top 3 within 2 samples (real-machine test); running apps = Alt+Tab windows (visible, unowned, not tool, not cloaked) grouped by process; exe paths looked up only for shown rows
- [x] 3. Battery health and power: aggregate battery report (WinRT, no admin; WMI BatteryStaticData refuses standard users): design 83,000 mWh, full 64,560 mWh → 77.8% health on this laptop; charge rate in mW ("Using 12.4 W"); cycle count from WMI when reported (0 here = not reported)
- [x] 4. Status mode in the island: CPU, GPU (+disk), memory and network tiles, one bar per core, top 5 apps (CPU or memory, grouped), drives and battery health; samples only while shown (demand withdrawn on unload); screenshot m6-status; Developer → Open island on <mode> now pins it open, close-island releases it
- [x] 5. Compact readings beside the pill: up to two metrics as an Ambient island item (any real activity comes first), sampled at the compact rate only while chosen (verified "CPU 8% · RAM 86%"); Status settings page (readings, refresh 0.5–10 s, alerts; `--open-settings status`); Developer → Readings beside the pill
- [x] 6. Alerts for high use: CPU, GPU or memory ≥90% for 30 s → one amber island alert per episode (episode ends 10 points below the threshold; 10 min cooldown; tested); sampled every 5 s while on; the pet's hot-CPU check now reads the same samples (its own sampling removed) and panics on the alert; the Status view samples only while visible (was 1 s while collapsed); idle 0.160% with alerts on
- [x] 7. Dashboard window: CPU, GPU, memory and network over 1 h / 6 h / 24 h from per-minute history (SQLite migration 4, one averaged row a minute, 24 h kept, pruned hourly; HistoryRecorder samples every 10 s); own OnRender line chart instead of LiveCharts2 (DECISIONS); dataviz palette slots 1–2 validated for dark (CVD ΔE 26.8); hover crosshair with the minute's reading; opens from the tray, the Status view's Dashboard button and `--dev open-dashboard`; screenshot with live data checked. Memory (`--dev dashboard-cycle`, aggressive GC): every window collected (0/10 alive), managed heap flat (+0.01 MB); private bytes +2.8 to +4.4 MB per 10 cycles once warm, but the very first open costs a one-time ~31 MB native (~18 MB if Settings was opened first) that stays after close. Owner call: is the warm baseline acceptable for "within 10 MB"?
- [x] 8. Sensor Helper spike, exit demo, measurements: GPU temperature from WDDM (any vendor, no admin, 47 °C = nvidia-smi; NVML tried and dropped: +14 MB that never unloads); a sleeping dGPU is never queried (PnP power state first); read only while the Status view is on screen. Islet.SensorHelper (LHM 0.9.6 + owner-installed PawnIO, never WinRing0): elevated through UAC on request, only pushes reports out over Islet's CurrentUserOnly pipe with a 256-bit token, exits with Islet; non-elevated pipe check verified ("not elevated"); CPU temperature in the Status view's CPU tile, with package power and fans on the Status settings page; "Enable Sensor Helper" steps without it. Fans (owner request): the OMEN's fans belong to the EC; WDDM GPU fan 0, Win32_Fan has no speed; the helper reports LHM fan sensors where they exist (FEASIBILITY.md). Also fixed: the `secrets/` ignore rule had kept the secret-store source out of git since M3 (ec101b3; a clean checkout now builds)

M5 (docs/plans/M5.md):
- [x] 1. Audio endpoints: default speakers and mic (volume, mute, mic mute) in sync both ways via Core Audio callbacks (real-endpoint round trip test); default-device and arrival notifications marshalled to the UI thread (NAudio 3 client); headphones/headset (form factor or name) → activity + accent glow (ACT-08); wheel step setting (2% default)
- [x] 2. Per-app mixer: sessions on the default speakers grouped by app (browser helpers together; names from the session or the exe description; playing first, system sounds last); per-app volume and mute; real-device test plays silence from the test process, changes only its own session and leaves the master untouched; MixerView rows (icon, name, slider, mute) refresh once a second only while shown; it appears in the Controls mode (task 7)
- [x] 3. Brightness: built-in panel via WMI (detected at 50% here), external monitors via DDC/CI with an unsupported monitor listed with its reason, all off the UI thread; Islet's brightness OSD from WmiMonitorBrightnessEvent; Windows' own OSD can't be suppressed (FEASIBILITY.md). Owner check: the external monitor
- [x] 4. Battery and power: PowerManager readings (hidden without a battery); island alerts for plugged in (green), unplugged, fully charged and low at 20/10/5% (configurable; each once per discharge, one alert for a big drop, the lowest red at High priority); battery saver state with an ms-settings fallback (no public toggle, FEASIBILITY.md); glyphs checked against Segoe Fluent Icons; tray Developer → Fake battery drives both the island and the pet
- [x] 5. Network, radios, Do Not Disturb: offline/limited/online live with SSID, bars and band (here: Wi-Fi · GharConnect · 5 GHz); island activities when going offline and coming back; Wi-Fi and Bluetooth switchable through Windows.Devices.Radios (access Allowed, both on; switching is an owner check), else ms-settings with the reason; DND = Islet's own, Windows' has no public toggle (FEASIBILITY.md)
- [x] 6. Devices and USB alerts: DeviceWatcher for removable drives and paired Bluetooth (classic + LE, connected state); devices present at start never announced; USB plug/unplug → one island activity each (1 s gate, tested); earbud battery found on the hands-free PnP device by container (OnePlus Nord Buds 3 Pro 100%, Stone Ignite 60%, JBL 80%); L/R/case not exposed, so CTL-21 stays off (FEASIBILITY.md); the pet reacts to headphones, USB and network events with its own pose and line (Developer → Fake device event). Owner check: a flash drive
- [x] 7. Controls mode in the island: tiles (Wi-Fi, Bluetooth, mic, Islet focus, battery saver → settings), volume with mute, brightness per screen (DDC/CI calls queued one at a time), battery and network line, Apps page (per-app mixer) and Devices page (one row per headset, battery while connected); island-accent sliders; every control a named button or slider (UIA pressed Apps, Back, Devices); Developer → Open island on <mode>; screenshots m5-controls*
- [x] 8. Volume keys OSD (opt-in WH_KEYBOARD_LL taking only the 3 volume keys; install/remove tested; off by default), Controls settings page (--open-settings controls), exit demo and measurements (below)

M4 (docs/plans/M4.md):
- [x] 1. Pip rig and pet window: 11 expressions, breathing and blinks, 50–200% and 20–100% live (sheet: `Islet.exe --dev-pip-sheet <png>`, DEBUG); awake idle 0.19% CPU, 45 MB private working set
- [x] 2. Taskbar world, walking, staying on top: floor = work-area bottom per display (taskbar top edge; auto-hide → screen bottom); walks end to end and turns; topmost re-asserted on foreground change; hidden for fullscreen on its display (owner check: F11 video, clicking the taskbar)
- [x] 2b. Owner's pick: Shin-chan sprite character (DECISIONS.md 2026-11-03); 8 clips from the owner's art, moods map to poses; walking 0.52% CPU, 48 MB private
- [x] 3. Drag, throw, land: press-drag with pointer capture, release velocity (last 80 ms), gravity, wall and floor bounce across displays, squash on landing (sit pose), shaken → dizzy (wiggle) for 4 s, tap → happy hop; new art: held, sit, alert, stand, 2-frame dance (owner check: throw him)
- [x] 4. Mood engine, behaviours, sleep: signals → scores with half-lives, 4 s dwell and a margin (no flicker); utility picker (wander, idle, sit, look at cursor, nap) from mood and needs, never three in a row; asleep after N idle minutes (GetLastInputInfo) via the drowsy pose, wakes with a yawn; live: varied picks over 90 s, 0.54% CPU including walks
- [x] 5. Speech bubbles: Baloo 2 (OFL, bundled with OFL.txt), typewriter at 40 chars/s, 4 s hold and fade, up to 3 waiting, repeats dropped, cut to two lines, kept inside the work area with the tail on the pet (below it when there's no room above); talking pose while typing; says hello on start and speaks on tap, shake, landing, sleep, waking and curiosity
- [x] 6. Reactions: music → dance on detected beats (bass onsets, ±60 ms on a synthetic 120 BPM track); battery low / charging / full (PowerManager); CPU ≥85% for 30 s → panic and sweat (GetSystemTimes every 5 s while showing); new activities → look up; Claude done → victory + bubble (verified live with a replayed Stop), error → cry, needs input → peek; agents working → Focused and the sprout pulses. Typing rate (PET-16, opt-in Raw Input) moves to task 7 with its settings switch
- [x] 7. Tray, Find My Pet, petting, settings page, developer menu: tray Hide pet (walks to the tray at 4× pace, then hides) / Show pet / Find My Pet; Ctrl+Alt+P and `--find-pet` pop him next to the pointer on its display with a ring, a chirp and a bubble (verified live); stroking back and forth pets → In love (flowers + bubble); Pet settings page (show, character Shin-chan/Pip, size, opacity, sleep after, typing, sounds; `--open-settings pet`), size verified live via UIA (135 → 203 px at 150%); PET-16 typing rate opt-in via Raw Input event counts only (on/off verified); developer menu: force mood, fake battery, hot CPU
- [x] 8. Exit demo and measurements (below); owner's live checks pending

M3 (docs/plans/M3.md), self-verified with recorded hook events replayed through isletctl:
- [x] 1. Secure local IPC (current-user pipe, DPAPI token) and Credential Manager secret store
- [x] 2. isletctl hook bridge (NativeAOT, stable copy in %LOCALAPPDATA%\Isletin)
- [x] 3. Agent events and sessions (verbs, truncation, out-of-order reconciliation)
- [x] 4. Island agent activity, Agents mode, focus the session's terminal or VS Code
- [x] 5. Decision cards: permission, question, plan; FIFO; timeout = no decision
- [x] 6. Alerts: done (green), errors by type (red), needs-input sound (amber); per-type mutes
- [x] 7. History (SQLite, retention, search), Agents settings page, Connect/Disconnect, `isletctl agents`
- [x] 8. Sandbox, replayed exit demo, latency numbers

## M14 exit demo (Release hardening, plus M13's shortcuts, tabs and backups)
Self-verified (dev actions, UI Automation and PrintWindow captures, no mouse or keyboard):
- [x] Shortcuts: remapped and reset in Settings > Shortcuts; a chord another app holds is refused with the reason (0669c57)
- [x] Tabs: reordered and hidden in Settings > Island; the island follows at once (01a38ee)
- [x] Backups: the daily one appeared 30 s after start (47 ms, 5.2 MB); a restore chosen in Settings is applied at the next start, before anything opens the data (2bfcaa8)
- [x] Battery saver: 32 frames a second with it on, 67 to 161 without; visualizer and glow off, the pet at half pace, readings half as often (18bacbe)
- [x] Error report: a real export scanned for the owner's name, IPs, keys and source paths: none left (0ccc8c9)
- [x] Wipe: steps tested on temp folders; the live preview found 2 hook connections and 4 saved keys and removed nothing (0ccc8c9)
- [x] Installer: scripts/package.ps1 built 0.1.0 and 0.2.0 (109 MB full, 0.5 MB delta); the Release build starts in 1.1 s warm (6b5b4dd)
- [x] Accessibility: the title bar buttons were unnamed in every window; named now (833aa0d)
- [x] Repository: README with the demo, screenshots, LICENSE (MIT), NOTICE, CONTRIBUTING, CODE_OF_CONDUCT, SECURITY, issue and PR templates, CI
- [x] Measured: 0.70% CPU over 60 s; 181 MB private (discrete-GPU mode)
- [ ] Owner: record a shortcut in Settings > Shortcuts; restore a backup once
- [ ] Owner: install Setup.exe from artifacts/releases when you want, and publish a release (docs/RELEASING.md)
- [ ] Owner: set the GitHub About description and topics; remove the Shin-chan sprites and purge them from history before making the repository public
- Found: Ctrl+Alt+L has been held by another app since this evening (error 1409); Islet reports it in Settings > Shortcuts. Pick another chord there or close that app.

## M11 exit demo (Agents v2 and analytics, Claude Code only)
Self-verified (dev actions, a self-rendered window image, the owner's real transcripts read for numbers only):
- [x] Usage from Claude Code's transcripts: 19,793 replies from 75 files on first read (6.6 s, background), then only new lines; replies split over lines counted once (1,690 of them on this PC, all identical) (7f70e33)
- [x] API-equivalent cost at list prices as of 2026-10-06 (Opus 5.5 fully stated: $4 / $20 / $5 / $8 / $0.20); derived prices marked; override file (96f352c)
- [x] Agents tab: "Today 121.3M tokens · $40.27 · 7 days $436.24" under the limit bars (c192f88)
- [x] Warnings: the owner's weekly limit at 97% raised one "Weekly limit: 90% used" alert; none after a restart; budgets in Settings → Agents (fd4afef)
- [x] Usage window: tiles, daily bars (7 or 30 days, cost or tokens, hover for the day), by model and by project (50eefdb)
- [x] Measured: 0.319% CPU over 60 s while a Claude Code session keeps writing (0.072% with nothing happening, M10); 156.6 MB private, 129.6 MB after a full collection (discrete-GPU mode)
- [ ] Owner: click the usage line in the Agents tab; switch 7 / 30 days and Cost / Tokens; hover a bar
- [ ] Owner: optionally set a daily or weekly budget in Settings → Agents
- Not built (owner's choice): Codex, Cursor, Antigravity, website and revenue widgets, custom providers

## M10 exit demo (Phone link)
- [x] Owner: the phone uploaded to the PC through the QR, the certificate warning and the PIN (owner confirmed 2026-11-05)
- [x] Sessions: one-time token, 6-digit PIN, 5 wrong PINs lock it (over HTTPS too), 10-minute expiry also for a phone that already has its key, closed → 410 (e8cbe6c, fcb0ce0)
- [x] Server: listens only on the home-network address (192.168.1.6) of a network Windows marks Private, on a random port, only during a session; no token → 404; plain HTTP refused; nothing listening after Stop (fbce748)
- [x] Files: traversal names land inside Downloads\Islet under a safe name; oversize and size-less uploads refused before writing; send sessions serve only offered files; 1 GB arrives whole over loopback in under 3 s (HTTPS)
- [x] Certificate: ECDSA P-256 per install, DPAPI-sealed on disk, fingerprint shown on the PC (35229fe)
- [x] Measured with no session: 0.072% CPU over 60 s; 149.3 MB private (118.5 MB after a full collection, discrete-GPU mode); Kestrel not loaded
- [ ] Owner: Send to phone from the shelf and download on the phone
- Not built (owner's choice): LocalSend (PHN-01's LocalSend part)

## M9 exit demo (Tools II)
Self-verified (developer actions, idle-gated self-tests, window captures; no synthetic mouse or keyboard input; nothing recorded from the microphone):
- [x] Launcher (Ctrl+Alt+L; Ctrl+Alt+Space is taken here): 264 apps indexed (57 Store apps) in about 1.1 s off the UI thread; the box has the keyboard 197 ms after the shortcut; "notepad" ranks Notepad first and opens it (the self-test closed only the Notepad it opened); four results with the shell's icons; sums still answer inline (e3410d1, 80a1bb7)
- [x] Settings search: 59 ms-settings: pages; "bluetooth", "wifi", "display", "sound", "wallpaper", "uninstall" each rank the right page first (80a1bb7)
- [x] Shelf: a folder, a text file, a PNG and a WAV on the shelf with Explorer's thumbnails; the drag-out data carries the real paths (199cd42)
- [x] PNG → WebP in the app in 363 ms, saved next to the original and put on the shelf; PNG, JPG, WebP, AVIF and ICO all decode back at their size (8f65e1f)
- [x] FFmpeg on request: the pinned 9.0.2 build's SHA-256 matched the publisher's on a full download; a wrong hash is deleted before unpacking (479f82c)
- [x] Voice memos: list, rename (a bad name refused) and delete to the Recycle Bin on a memo encoded from a tone without the microphone (7d42142)
- [x] Wallpaper: every display listed; display 1 set to its own wallpaper round-trips; the picker shows Pictures as thumbnails (dff3cbf)
- [x] Link previews: example.com's title in 271 ms, github.com's title and picture in the clipboard history, a router address refused (66b088e)
- [x] Measured: idle 0.229% CPU over 120 s; private memory 150.7 MB at 3 min (136.0 MB after a full collection; managed heap 10.3 MB), at the 150 MB budget because the laptop is in discrete-GPU mode and the NVIDIA driver loads into Islet; 811 tests (809 pass, 2 skip: one online-only, one needs an ffmpeg.exe)
- [ ] Owner: Ctrl+Alt+L, type a few letters of an app, Enter; type "bluetooth"
- [ ] Owner: drag files onto the island (the Shelf tab opens), then drag one back out into Explorer
- [ ] Owner: on the shelf, Download FFmpeg once, then convert tone.wav to MP3
- [ ] Owner: Tools → Memo, say something, Stop; play it in Memos (note: Documents is in your OneDrive, so memos sync there)
- [ ] Owner: Tools → Wallpaper, click a picture
- [ ] Owner: hover a copied link in Ctrl+Alt+V

## M8 exit demo (Tools I)
Self-verified (developer actions, UI Automation, window captures; no synthetic mouse or keyboard input):
- [x] Clipboard: text, a link, an image and a file go into the encrypted history; they come back exactly when put back (image 64×48 and the right colour, file path, text, link); copies marked by the three password-manager markers are skipped and never logged (2c62f79, 2911612, ad8642c)
- [x] Search across 2,000 items answers in under 50 ms (test); Ctrl+Alt+V window with filters, pin, delete, incognito; Settings → Clipboard
- [x] Screenshots in physical pixels: region matches an independent grab on every sampled pixel; 1920×1080 on a 125% display; window capture is the visible frame (e76ab4d)
- [x] Snip (Ctrl+Alt+X): frozen screens, region, window, freeform (transparent outside), full screen; editor with crop, arrow, box, highlight, text, pixelate (blocks uniform, nothing of the original), undo/redo, copy, save, pin, Lens (7493b4e, db6cb01)
- [x] OCR (Ctrl+Alt+O): a rendered sentence reads back exactly; a screen region reads its lines; banner shows counts only (5830793)
- [x] Colour picker (Ctrl+Alt+C): a pick matches the screen pixel; HEX, RGB, HSL, OKLCH round-trip within 0.5% over 4,913 colours (2d74d7a)
- [x] Draw on screen (Ctrl+Alt+D) (a79ad02); Tools mode: calculator, units, currency (ECB via Frankfurter), QR (decodes with ZXing), keep-awake (Ctrl+Alt+K, "Awake · 30m" in the pill) (de04cd5)
- [x] Measured: copy → history 138–156 ms; idle 0.683% CPU with the pet awake (M4 awake: 0.72%); private working set 89.4 MB with 21 clipboard items; 724 tests (723 pass, 1 online-only skip)
- [ ] Owner: drag an image row into Paint and a file row into Explorer; copy from your password manager; Ctrl+Alt+X/O/C/D/K; scan a Tools QR with your phone
- [ ] Owner: idle CPU with the pet asleep (needs the PC idle for the "sleep after" minutes)
## Pet v2 and colour refresh (the owner's prototype, docs/plans/pet-v2.md)
Self-verified (off-screen pose sheet `Islet.exe --dev-pet-sheet <png>`, captures of the pet and island windows, Pet event and Island banner developer actions; no synthetic mouse or keyboard input):
- [x] 1. 38 poses imported with face-measured scales (heads match); the old art stays as "Shin-chan (classic)" (db9c650)
- [x] 2. Pose motions (bob, shake, jump, sway, wiggle, breath), Z's and hearts; the owner's favourite kept: lifted he reaches up, thrown he flies, he lands sitting (db9c650)
- [x] 3. Events → poses: charger, droop, shiver, dance, excited on a new track, dizzy at 100%, laptop, scared, joy, victory or sorry on a decision, tantrum, sweat, wave on peek, love on hover, six click poses with lines, double-click wiggle, yawn → nap → nod off → sleep, surprised on waking, idle poses (d83c7c8)
- [x] 4. Island banners (agent done, tool failed, battery with charge sweep, volume bar, Now playing) and the monochrome default accent; Lagoon teal selectable; pet droops when the music stays paused (3d7398d)
- [x] 5. Measured: asleep 0.228% CPU (60 s, budget 0.5%); private working set 92.2 MB; 634 tests (633 pass, 1 online-only skip)
- [ ] Owner: try the pet (hover, click, double-click, drag up and drop), a real agent run, plugging in, the volume keys, a song change and pause; pick Monochrome or Lagoon teal in Settings → Island

## M7 exit demo
Self-verified (screenshots in the session scratchpad; UI pressed through UI Automation; no synthetic mouse or keyboard input):
- [x] An ICS feed (Google's public Indian holidays) shows in Today and Month; a meeting's countdown beside the pill ("Test meeting in 21 min · Google Meet") and a Join button
- [x] Timers and stopwatch: on time, survive a restart, fire after Islet was closed
- [x] `isletctl notify` banner ("Build done"), with exit codes and silence when Islet isn't running
- [x] Filters (muted word), quiet hours (held, then shown), priorities and custom sounds through the notification policy
- [x] Measurements: idle 0.050% CPU with a feed loaded (quiet run), 0.168% while a timer ticks in the pill; private working set 93.4 MB after a fresh start (budget 150 MB)
- [ ] Owner: paste a real Google or Outlook secret iCal address in Settings → Calendar; see today's meetings and press Join on one
- [ ] Owner: `& "$env:LOCALAPPDATA\Islet\bin\isletctl.exe" notify --title Hello` from a terminal; set quiet hours and a sound in Settings → Notifications

## M6 exit demo
Self-verified (screenshots in the session scratchpad; no synthetic mouse or keyboard input):
- [x] The pill shows 2 chosen metrics ("CPU 8% · RAM 86%"); the Status view and the dashboard with live history
- [x] Alerts: one per episode with a 10 min cooldown (tests); the pet panics on them
- [x] Numbers: RAM 84.7% vs WMI 84.1%; C: 85% of 475.8 GB; battery health 77.8%; GPU temperature 47 °C = nvidia-smi
- [x] Measurements (60 s, island collapsed): Islet 0.111% CPU with alerts, history and the pet (asleep for part of it); private 99–111 MB across runs; Sensor Helper 0.010% CPU, 9–12 MB
- [x] Owner: CPU vs Task Manager while busy (owner confirmed 2026-11-04)
- [x] Owner: PawnIO installed, Settings → Status → Start Sensor Helper, Yes: "CPU 64°C · 29.2 W" (elevated helper, 12 MB); fans: none visible to LHM on the OMEN 16 (EC-owned), as expected (owner confirmed 2026-11-04)
- [x] Owner: hover the dashboard charts (the crosshair and the minute's readings); the dashboard's one-time first-open memory accepted (owner confirmed 2026-11-04)
- [x] Owner: with nothing using the NVIDIA GPU (on battery), open the Status view: the GPU tile says "asleep" and the GPU stays asleep (owner confirmed 2026-11-04)

## M5 exit demo
Self-verified (screenshots in artifacts/screens/m5-*, dev/*; no synthetic mouse or keyboard input):
- [x] Volume, mute and mic in sync both ways; the island shows changes made anywhere (external mute → "Muted", unmute → "Volume 48%")
- [x] Per-app mixer: Chrome, Edge WebView, WhatsApp, System sounds; one app's change leaves the master alone (real-device test)
- [x] Brightness: built-in panel via WMI (50%); island OSD on change; Windows' own OSD can't be suppressed (FEASIBILITY.md)
- [x] Battery alerts: charging, unplugged, full, 20/10/5% (fakes from the developer menu; logic tested)
- [x] Network: "Wi-Fi · GharConnect · 5 GHz"; offline and back-online alerts; Wi-Fi and Bluetooth switchable (access Allowed)
- [x] USB drive alerts, one each way (owner confirmed); headphones connected (owner confirmed) and disconnected alerts
- [x] Earbud battery read from the hands-free device (OnePlus 100%, Stone 60%, JBL 80%); shown only while connected
- [x] Controls mode: tiles, sliders, status line, Apps and Devices pages pressed through UI Automation
- [x] Pet reacts to headphones, USB and network events (developer fakes, screenshots)
- [ ] Owner: turn Wi-Fi and Bluetooth off and on from the Controls tiles
- [ ] Owner: Settings → Controls → "Show Islet's volume instead of Windows'" on; press the volume keys (island OSD, no Windows flyout); switch it off again
- [ ] Owner: external monitor brightness (DDC/CI) from the Controls slider
- [ ] Owner: Apps page: move one app's slider and mute one app

## M4 exit demo
Self-verified (screenshots in artifacts/screens/m4-*; no synthetic mouse or keyboard input):
- [x] Walks the taskbar end to end and turns; stands on the taskbar's top edge (sampled positions over 40 s)
- [x] Picks its own behaviours: wander, idle, sit, look at the cursor (log over 90 s); moods with no flicker (tests)
- [x] Bubbles above the head, inside the screen, talking pose while typing ("Here I am!", "Claude's done!")
- [x] Claude Code finishing → victory pose + bubble (replayed Stop); tool failures show one line in the island
- [x] Find My Pet (`--find-pet`) moves it next to the pointer; Pet settings size 100 → 150% applies live (UIA); typing counter on/off
- [x] Beats found within ±60 ms on a synthetic 120 BPM signal; battery, CPU and petting logic tested
- [ ] Owner: drag and throw him (arc, bounce, squash into the crouch); shake him (dizzy)
- [ ] Owner: stroke back and forth over him (hearts eyes, then flowers and a bubble)
- [ ] Owner: play a 120 BPM song (dances on the beat); plug in the charger (victory grin)
- [ ] Owner: leave the PC alone 5 min (drowsy, then asleep with the bubble); move the mouse (yawns awake)
- [ ] Owner: tray Hide pet (walks to the tray, hides), Show pet; Ctrl+Alt+P on the external monitor; F11 video hides him; clicking the taskbar doesn't
- [x] CPU idle with him asleep (60 s): 0.153% (measured 2026-11-04 while the owner was away; see the M5 row)

## M3 exit demo
Replayed through the installed isletctl into the running app (screenshots in artifacts/screens/m3-*), UI pressed with UI Automation:
- [x] Live activity: "Running npm test…" in the island; amber "Waiting for permission: Bash"; Agents mode lists sessions; click focuses the terminal
- [x] Permission card: Approve → allow JSON, Deny → deny with message; question card answers → `updatedInput.answers`; plan card → allow / deny with feedback / ask
- [x] No answer for 45 s → no decision (45.1 s, empty stdout); the duplicate PermissionRequest for AskUserQuestion → no card (51 ms)
- [x] Done banner with the reply preview (green); rate limit and tool failure are distinct red banners; sounds per type, each mutable
- [x] History search by project, command or file; retention prunes old sessions
- [x] Connect in the sandbox writes `.claude/settings.local.json`; Disconnect restores it exactly (Islet-created file removed); async entries skip decision events (16 ms, no card)
- [x] Hook latency: Islet closed 21.8 ms median (budget 30); running, async event 38.5 ms median (budget 50); process-spawn baseline 14.2 ms
- [x] Owner (confirmed 2026-11-03): live `claude` in sandbox/agent-playground: permission, question, plan, done banner, tool error, answered in the island
- [x] Owner (confirmed 2026-11-03): clicking a session in the Agents mode brings its terminal or VS Code to the front
- [ ] Owner, when wanted (optional): settings > Agents > "Connect every session", read the diff, Connect; Disconnect puts ~/.claude/settings.json back exactly (the backup sits next to it until then)

## M2 exit demo
Checked with a real Windows media session (muted test player in spikes/fake-player) and the real LRCLIB service:
- [x] Artwork (rounded, cached by hash), title with marquee, artist and album, live progress (interpolated), previous/play/next following the app's controls, session picker
- [x] Play/pause and seek reach the player through GSMTC (integration test); middle-click = play/pause
- [x] Artwork-coloured glow (ISL-14) and progress colour
- [x] Five-bar visualizer from loopback audio; capture stopped 40 ms after the player went away (budget 2 s); 0.29% CPU while visualizing
- [x] "Now playing" banner once per track; "#shorts" clips stay quiet (Quiet Feed)
- [x] Synced lyrics: LRCLIB returns timed lines for "Blue Monday" (opt-in online test); cache and offline paths tested; off until switched on
- [x] Idle CPU 0.002% with the music mode on and nothing playing; 37.9 MB
- [x] Owner (confirmed 2026-11-03): real players, lyrics, wheel volume and Shorts

## M1 exit demo
Seen in the real app (screenshots in artifacts/screens/m1-*):
- [x] Notch, capsule and minimal at the top centre; only the shape catches clicks
- [x] Hover peeks, click expands with a spring; click-away, Esc and auto-collapse close it; double-click pins
- [x] Four placeholder modes switch (←/→, Shift+wheel, clicking the mode row) with a slide; height follows the mode
- [x] Docks left and right (Alt+drag along the edge, resize grip, saved per display)
- [x] A full-screen window hides it; it's back ~100 ms after; a maximized window makes it Minimal
- [x] Theme, accent (lagoon, custom, Windows, wallpaper) and opacity change live from settings > Island
- [x] Ctrl+Alt+I opens it with keyboard focus and hands focus back; tray shows/hides it
- [x] Developer menu posts activities by priority; Critical interrupts, Low waits
- [x] Idle CPU 0.000% over 60 s with the island visible
- [ ] Owner: plug in the external monitor (islands re-place; "All displays" shows one per display)
- [ ] Owner: an F11 browser video and a full-screen game hide it on that display only

## M0 exit demo (all seen in the real app, screenshots in artifacts/screens/)
- [x] Tray icon appears; menu: Open settings, Developer (Show HUD, Crash now), Quit Islet
- [x] A settings toggle survives a restart (Start with Windows on → quit → start → still on; Run entry written, and removed when off)
- [x] Diagnostics lists the OS build and 8 capabilities with reasons and fix buttons
- [x] "Crash now" writes a crash file with the last log lines and offers a restart; Yes restarts Islet
- [x] Two early crashes in a row → next start in safe graphics mode, with an info bar saying why
- [x] `/verify` all green: build with warnings as errors, 57 tests, format

## Wins
- ✅ Agent hub: Claude Code activity in the island, decision cards (approve, deny, answer, plan), alerts with glow and sound, history, Connect/Disconnect with exact restore
- ✅ Music mode: artwork, marquee, seekable progress, controls, session picker, artwork glow, 5-bar visualizer, Now playing banners with Quiet Feed, opt-in synced lyrics, wheel volume
- ✅ Island settings page; accents from lagoon, custom, Windows or each display's wallpaper (OKLab k-means + contrast guard)
- ✅ Activities show in the island with a glow; developer menu posts them by priority
- ✅ Hides for full-screen apps, goes Minimal for maximized windows, per display
- ✅ One island per display; side docks; Alt+drag and resize saved; optional AppBar reservation
- ✅ Four modes with the mode row; disabled modes aren't loaded
- ✅ Island states: hover peeks, click expands with the spring, click-away/Esc/auto-collapse, double-click pins; Ctrl+Alt+I opens with keyboard focus and hands it back
- ✅ Notch (concave ears), capsule and minimal render live; only the shape catches clicks
- ✅ Hook thread + global shortcuts with conflict reporting; HUD shows fps, render callbacks, timers
- ✅ Spring animator (exact damped oscillator) and activity engine
- ✅ isletctl.exe: 1.6 MB NativeAOT, starts and exits in ~12 ms
- ✅ Settings window with search, General, Network use and Diagnostics; redacted report copies to the clipboard
- ✅ Tray icon and menu, start with Windows, click-through developer HUD
- ✅ Crash handler with restart prompt; safe mode after two early crashes
- ✅ SQLite in WAL mode with versioned, rolled-back-on-failure migrations
- ✅ Settings with atomic writes, schema migration and corrupt-file backup
- ✅ Signal bus with reference-counted producers; capability registry
- ✅ Solution builds with warnings as errors, central packages and lock files

## Performance log
| Milestone | Idle CPU | Active CPU | RAM | Notes |
|---|---|---|---|---|
| M14 | 0.70% (60 s, owner idle, after the demo captures) | Release start 4.6 s cold, 1.1 s warm; battery saver caps animation at 30 fps | 180.7 MB private (discrete-GPU mode) | The package shares one .NET runtime between Islet and the sensor helper (144 → 109 MB) |
| M11 | 0.319% (60 s, while this Claude Code session wrote its log; reads 3 s after each change) | first transcript read 6.6 s in the background | 156.6 MB private, 129.6 MB after a full collection (discrete-GPU mode) | Usage tracking is event-driven plus a 10-minute rollover |
| M10 | 0.072% (60 s, no phone session) | 1 GB over loopback HTTPS in under 3 s | 149.3 MB private, 118.5 MB after a full collection (discrete-GPU mode) | Kestrel loads only when a session starts |
| M9 | 0.229% (120 s, pet awake, after M9's tools; nothing open) | launcher: keyboard in 197 ms, first search 114 ms (icons loading) | 150.7 MB private at 3 min, 136.0 MB after a full collection | Discrete-GPU mode: the NVIDIA driver (nvgpucomp64 77 MB, nvd3dumx 35 MB) loads into every app; Islet's managed heap 9.7 MB. M8's 89 MB was on the AMD iGPU |
| M8 | 0.683% (60 s, pet awake, clipboard listener on) | copy → history 138–156 ms | 89.4 MB private working set (21 clipboard items) | Clipboard listening is event-driven; overlays and the editor exist only while open |
| Pet v2 | 0.228% (60 s, pet asleep with Z's, island idle) | dancing not re-measured (no music to play on this machine without the owner) | 92.2 MB private working set | 38 poses decoded once (~7 MB); the pet window is taller (jump and effect room) and the Z's redraw at the asleep 10 fps |
| M5 | 0.153% (60 s, pet asleep, an agent working, after the sprout-pulse fix; was 0.75%) | walking 0.52% (M4) | 74.6 MB | The render loop had run at 165 fps for as long as an agent worked (the pet's sprout pulse counted as motion); it now idles |
| M4 | 0.72% awake (60 s: breathing at 12 fps plus walks); asleep: see M5 | walking 0.52% | 71.6 MB | Sprite frames decoded once and frozen; render loop only while moving |
| M3 | not re-measured (no new idle work: pipe waits on I/O, cards and alerts only on events) | hook 38.5 ms running / 21.8 ms closed (median) | n/a | Decision card timeout 45 s by default (10–55) |
| M2 | 0.002% (60 s, music mode on, nothing playing) | 0.29% music + visualizer (notch) | 37.9 MB | Capture stops 40 ms after playback ends; lyrics only with the owner's switch on |
| M1 | 0.000% (60 s, island visible) | ~1 frame per state change; render loop detached at rest | 38.8 MB private working set (island visible) | Warm start ~250–600 ms. Fixed: system-wide WinEvent location hook cost 0.44% idle; now scoped to the foreground process |
| M0 | 0.002% (60 s, tray only) | n/a (no island yet) | 27.7 MB private working set idle; settings window open 47 MB, 7.5 MB above baseline 35 s after closing | Warm start 233–249 ms to "Started". Wake-ups: no timers while idle (HUD and Diagnostics tick only while visible). Measured with Win32_PerfFormattedData_PerfProc_Process |

## Known issues and follow-ups
- Memory in discrete-GPU mode: 150.7 MB private at 3 min (budget 150), of which NVIDIA driver libraries are most; Islet's managed heap is about 10 MB. Re-measure in hybrid (iGPU) mode, and consider asking Windows to prefer the power-saving GPU for Islet (M14).
- Seek position: the Windows MediaPlayer test harness reported its post-seek position ~12 s off; check with Spotify/YouTube whether GSMTC positions after a seek need a correction.
- MUS-09 (24-band spectrum, P2) not built; ask before starting. MUS-15 VLC 3 connector deferred (FEASIBILITY.md).
- With "Use Minimal when a window is maximized" on, the idle island is the thin bar, so the visualizer bars don't show over a maximized window (banners still do).
- Not tested here (one display): hot-plug re-placement, All displays, Follow active window, per-display DPI. Code paths exist; needs the owner's external monitor.
- ISL-14 album-art glow and real mode content arrive in M2, M5, M6, M7. "Chosen display" placement exists in settings data but has no picker yet (shows as Main display).
- Activity glow is drawn as 6 soft rings (no blur effect); revisit with a cached bitmap if it looks banded on light wallpapers.
- NativeAOT publish needs the VS Installer folder on PATH (vcvarsall calls vswhere.exe); `scripts/publish-cli.ps1` adds it.
- UI Automation clients (screen readers, test scripts) hold WPF automation peers, so a closed settings window can stay in memory until the client lets go. Without a client it is collected within ~2 s.
- Windows 11 puts new tray icons in the overflow; drag it to the taskbar to keep it visible.
- Tray "Show/hide island", "Show/hide Pip" and "Pause 1 h" arrive with M1 and M4. HUD fps and timers, and the Ctrl+Alt+Shift+D hotkey, arrive with the render loop and HookThread in M1.
- Settings windows use the Windows accent colour (orange on this PC) through WPF-UI. DESIGN.md (M1) should say whether conventional windows keep the Windows accent or use lagoon.
- Ctrl+Alt+I means open/close (with focus); show/hide moved to the tray menu (DESIGN.md §6).
- Second-launch forwarding uses named events (one per command, e.g. `--open-settings agents`); argument forwarding over the agent pipe isn't needed yet.
- Decision card answer chips use the island accent; the card moves clear of the island when it expands (and back), placement unit-tested (CardPlacement).
- Working agents show a stepped dot spinner in the peek line (10 fps, only while the peek is on screen; 0.17% CPU while spinning; static glyph with reduced motion).
- PostToolUseFailure banners have no sound on purpose (failing commands are routine); revisit if the owner wants one.
- Live UI checks can be thrown off by real clicks while they run; restart Islet to clear queued cards.

## Session handoff
- M5 built (8 tasks): audio, mixer, brightness, battery, network and radios, devices, the Controls mode, opt-in volume keys. 421 tests pass (1 opt-in online).
- Next: the owner's M5 live checks (list above) and the open M4 ones; then M6 (System status) planning.
- Developer switches: `--dev <id>` (every tray Developer action, ids in DeveloperActions), `--open-settings agents|pet|controls`, `--find-pet`.
- New art: Dynamic_Iand/New folder, then `python scripts/make-pet-sprites.py "../../New folder" src/Islet.App/Assets/Pets/shinchan`.
- Local commits only; nothing pushed. The Shin-chan assets aren't covered by MIT: decide before any public push.
