# Progress

Current milestone: M3 — Agent hub v1 (not started)
Current task: none (M2 done 2026-11-03; owner checks with real players pending)
MVP = M0 to M4

Working mode (owner, 2026-11-03): build on my own, verify each task myself (build, tests, screenshots), commit locally, never push. Owner checks happen at milestone exits.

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
- [x] M2 Music (2026-11-03; real-player checks pending with the owner)
- [ ] M3 Agent hub v1 (Claude Code)
- [ ] M4 Pet v1 (Pip)
- [ ] M5 Command center
- [ ] M6 System status
- [ ] M7 Calendar and notifications
- [ ] M8 Tools I
- [ ] M9 Tools II
- [ ] M10 Phone link
- [ ] M11 Agents v2 and analytics
- [ ] M12 Pet v2
- [ ] M13 Customization and plugins
- [ ] M14 Release hardening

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

## M2 exit demo
Checked with a real Windows media session (muted test player in spikes/fake-player) and the real LRCLIB service:
- [x] Artwork (rounded, cached by hash), title with marquee, artist and album, live progress (interpolated), previous/play/next following the app's controls, session picker
- [x] Play/pause and seek reach the player through GSMTC (integration test); middle-click = play/pause
- [x] Artwork-coloured glow (ISL-14) and progress colour
- [x] Five-bar visualizer from loopback audio; capture stopped 40 ms after the player went away (budget 2 s); 0.29% CPU while visualizing
- [x] "Now playing" banner once per track; "#shorts" clips stay quiet (Quiet Feed)
- [x] Synced lyrics: LRCLIB returns timed lines for "Blue Monday" (opt-in online test); cache and offline paths tested; off until switched on
- [x] Idle CPU 0.002% with the music mode on and nothing playing; 37.9 MB
- [ ] Owner: Spotify and YouTube in a browser (and Apple Music if installed): artwork, controls, seek, switching between them
- [ ] Owner: turn on Lyrics (music view or Network use) and play a popular song: the current line follows the music
- [ ] Owner: wheel over the island changes the volume and shows the OSD; Ctrl+wheel changes only the player
- [ ] Owner: scroll YouTube Shorts for a minute: no banners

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
| M2 | 0.002% (60 s, music mode on, nothing playing) | 0.29% music + visualizer (notch) | 37.9 MB | Capture stops 40 ms after playback ends; lyrics only with the owner's switch on |
| M1 | 0.000% (60 s, island visible) | ~1 frame per state change; render loop detached at rest | 38.8 MB private working set (island visible) | Warm start ~250–600 ms. Fixed: system-wide WinEvent location hook cost 0.44% idle; now scoped to the foreground process |
| M0 | 0.002% (60 s, tray only) | n/a (no island yet) | 27.7 MB private working set idle; settings window open 47 MB, 7.5 MB above baseline 35 s after closing | Warm start 233–249 ms to "Started". Wake-ups: no timers while idle (HUD and Diagnostics tick only while visible). Measured with Win32_PerfFormattedData_PerfProc_Process |

## Known issues and follow-ups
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
- Second-launch forwarding uses named events for now; full argument forwarding over the secured pipe comes with PLT-03 (M3).

## Session handoff
- M2 done: 8 tasks, 213 tests (1 opt-in online), exit demo checked with a real media session; four owner checks with real players listed above.
- Next: M3 planning (Agent hub v1, Claude Code): read SPEC §5.7.1 contract; agent hooks only in sandbox/agent-playground until M3 exit tests pass; never edit ~/.claude without backup, diff preview and consent.
- spikes/fake-player is the media test harness (dotnet build spikes/fake-player); ISLET_ONLINE_TESTS=1 runs the LRCLIB test.
- Local commits only; nothing pushed.
