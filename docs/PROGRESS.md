# Progress

Current milestone: M1 — Island shell (not started; needs docs/DESIGN.md approval first)
Current task: none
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
- [ ] M1 Island shell
- [ ] M2 Music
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

## M0 exit demo (all seen in the real app, screenshots in artifacts/screens/)
- [x] Tray icon appears; menu: Open settings, Developer (Show HUD, Crash now), Quit Islet
- [x] A settings toggle survives a restart (Start with Windows on → quit → start → still on; Run entry written, and removed when off)
- [x] Diagnostics lists the OS build and 8 capabilities with reasons and fix buttons
- [x] "Crash now" writes a crash file with the last log lines and offers a restart; Yes restarts Islet
- [x] Two early crashes in a row → next start in safe graphics mode, with an info bar saying why
- [x] `/verify` all green: build with warnings as errors, 57 tests, format

## Wins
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
| M0 | 0.002% (60 s, tray only) | n/a (no island yet) | 27.7 MB private working set idle; settings window open 47 MB, 7.5 MB above baseline 35 s after closing | Warm start 233–249 ms to "Started". Wake-ups: no timers while idle (HUD and Diagnostics tick only while visible). Measured with Win32_PerfFormattedData_PerfProc_Process |

## Known issues and follow-ups
- NativeAOT publish needs the VS Installer folder on PATH (vcvarsall calls vswhere.exe); `scripts/publish-cli.ps1` adds it.
- UI Automation clients (screen readers, test scripts) hold WPF automation peers, so a closed settings window can stay in memory until the client lets go. Without a client it is collected within ~2 s.
- Windows 11 puts new tray icons in the overflow; drag it to the taskbar to keep it visible.
- Tray "Show/hide island", "Show/hide Pip" and "Pause 1 h" arrive with M1 and M4. HUD fps and timers, and the Ctrl+Alt+Shift+D hotkey, arrive with the render loop and HookThread in M1.
- Settings windows use the Windows accent colour (orange on this PC) through WPF-UI. DESIGN.md (M1) should say whether conventional windows keep the Windows accent or use lagoon.
- Second-launch forwarding uses named events for now; full argument forwarding over the secured pipe comes with PLT-03 (M3).

## Session handoff
- M0 done: 8 tasks, 57 tests, exit demo seen in the app, budgets met.
- Next: M1 planning. First write docs/DESIGN.md for owner approval, and ask the ISL-19 question (Appendix A: AppBar reservation).
- Local commits only; nothing pushed.
