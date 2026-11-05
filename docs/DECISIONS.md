# Architecture decisions (ADRs)

Format: context → decision → consequences. New decisions get the next number. Never rewrite an accepted ADR; supersede it with a new one.

## ADR-001: Stack is C# / .NET 10 + WPF (accepted)
- Context: about 240 features, most needing deep Windows integration (WinRT media, OCR, radios, BLE; Core Audio; low-level hooks; AppBar; DDC/CI; sensors), always-on overlays with tight CPU and RAM budgets, and polished motion. The owner knows Java, Kotlin, C/C++, Python and Flutter.
- Decision: C# on .NET 10 LTS with WPF; WPF-UI for conventional windows; CsWin32 for P/Invoke; NAudio for audio; LibreHardwareMonitorLib only inside the optional Sensor Helper.
- Why: first-class WinRT and Win32 access; the Windows-specific libraries we need exist for .NET; WPF has a long track record with transparent topmost overlays; C# reads like Java and Kotlin.
- Rejected: Tauri 2 (great web UI, but a Rust learning curve, WebView2 memory cost for always-on windows, and the audio and sensor libraries we need are .NET); Electron (memory); WinUI 3 (friction with transparent topmost overlays); Avalonia (viable, fewer Windows-specific examples).
- Consequences: Windows-only. The island and the pet are custom-drawn. We own the spring animator.

## ADR-002: Process model and IPC (accepted)
- Islet.exe (standard user, single instance) + isletctl.exe (NativeAOT CLI) + an optional elevated Sensor Helper + out-of-process plugins.
- IPC: named pipes restricted to the current user's SID plus a per-install token (DPAPI-protected).
- Consequences: a crash in a plugin or the helper can't take the island down; elevation stays opt-in and isolated.

## ADR-003: Agent integration through command hooks + the isletctl bridge (accepted)
- Claude Code, Cursor and Codex call `isletctl hook <agent>` (exec form). The bridge forwards events to Islet over the pipe and, for decision events, waits for my choice with a timeout.
- Why not HTTP hooks: when Islet is closed, a failing HTTP hook shows errors inside the agent; the bridge exits silently instead. HTTP hooks remain an optional advanced mode for Claude Code.
- Why not log polling alone: decisions need a synchronous channel. Logs are still used for usage numbers.

## ADR-004: Plugins run out of process, JSON-RPC 2.0 over stdio (accepted)
- Any language, crash isolation, permission-gated, declarative widgets rendered by Islet (no plugin UI code runs in-process).

## ADR-005: Unpackaged app + Velopack (accepted)
- Simplest path for global hooks, the startup entry, updates and channels.
- Trade-off: APIs that need package identity (for example UserNotificationListener) are out of v1. Revisit with a sparse package if needed.

## 2026-11-03: the pet is Shin-chan (owner's call)
- The owner chose Shin-chan sprites as the pet, overriding SPEC §3.6 and §4.6 ("original pet and art"). They were told the character is third-party IP (Crayon Shin-chan, © Yoshito Usui / Futabasha) and chose to keep it in this repo.
- Source art: the owner's AI-generated images in `Dynamic_Iand/New folder`. `scripts/make-pet-sprites.py` cuts them into frames under `src/Islet.App/Assets/Pets/shinchan` (the watermarked sheet and the overlapping hand-to-mouth strip aren't used).
- Pip, the original vector rig, stays selectable (`Pet.Character = "pip"`); behaviour code drives both through the same pose.
- Before any public push: decide whether the Shin-chan assets stay (the MIT licence doesn't cover them) or move to a local-only folder.

## 2026-11-04: dashboard charts are drawn by Islet, not LiveCharts2
- SPEC SYS-15 and the M6 plan name LiveCharts2 (SkiaSharpView.WPF). The dashboard instead uses its own `LineChart`: one FrameworkElement that draws frozen StreamGeometry in OnRender.
- Why: the exit check is memory after 10 open/close cycles. SkiaSharp brings a native renderer and its own surfaces on top of WPF's, while four line charts of at most 1,440 points need none of that. No new dependency, nothing to license, and the chart maths (`HistoryChart`) is pure and unit-tested.
- Trade-off: no zoom or pan and no animated transitions. Revisit if the dashboard grows beyond line charts.
- History: one averaged row a minute (SQLite `system_minutes`, kept 24 h), recorded from a 10 s sampler demand, so the disk is written once a minute rather than every sample.

## 2026-11-04: scripts can't post Critical banners
- `isletctl notify --priority` accepts low, normal or high. Critical is the only priority that breaks through Do not disturb (SPEC §3.3). Any process running as the owner can read the install token, so a script's own say-so isn't enough to interrupt DND.
- Task 5's per-source rules can map the "notify" source higher if the owner chooses; that's the owner's decision, made in settings, not the script's.
- A script's title and body are shown but never logged: they can contain anything.

## 2026-11-04: Units without UnitsNet (M8, TLS-14)
- Context: SPEC names UnitsNet for the unit converter.
- Decision: a compact unit table in Islet.Core.Tools.Units (length, mass, volume, area, speed, time, data, energy, temperature).
- Why: UnitsNet is several MB of assemblies for hundreds of quantities nobody converts from an island; the table covers everyday units with tests, and Islet's memory budget is 150 MB.
- Revisit: if the owner asks for units the table doesn't have.

## 2026-11-04: Snip on Ctrl+Alt+X, not Ctrl+Alt+S (TLS-08)
- Context: on the owner's HP laptop, HP's system-information tool owns Ctrl+Alt+S; RegisterHotKey fails with error 1409, so the snip shortcut never fired.
- Decision: Ctrl+Alt+X ("cut out"), checked free on the owner's PC. Ctrl+Alt+A was also free but is a common screenshot key in other apps.
- Revisit: when shortcuts become editable in settings.

## 2026-11-04: M9 scope and the launcher key
- The owner chose, of M9's P2 rows, only TLS-26 link previews. TLS-17 font detector and TLS-27 cursor packs are not built; the exit demo drops "cursor pack applied and restored".
- The launcher is Ctrl+Alt+L (owner's choice). Ctrl+Alt+Space, the spec's default, is taken on the owner's PC (RegisterHotKey error 1409), as is Ctrl+Alt+M.

## 2026-11-05: Image conversion with Magick.NET 14.17.2; HEIC is read, not written (M9, TLS-21)
- Magick.NET-Q8-x64 14.17.2 (Apache 2.0) rather than the brand-new 15.0 major; about 40 MB on disk, loaded only when a conversion runs.
- Targets: PNG, JPG, WebP, AVIF, ICO. HEIC (and HEIF) files convert from, not to: writing HEIC needs an HEVC encoder that Magick.NET doesn't ship (x265 is GPL).
- Conversion lives in the shelf: an image's convert button, then a format chip. The result goes next to the original, never over an existing file ("name (2).webp").

## 2026-11-05: FFmpeg 9.0.2 essentials, pinned by SHA-256, on request only (M9, TLS-21)
- Build: gyan.dev ffmpeg-9.0.2-essentials_build.zip (114,768,076 bytes), SHA-256 60f467265b1e312373dbcd92200c2618a74850f98d3d078e94296bb3fa2047ba. The pinned hash was checked against a full download on 2026-11-05 and matched the publisher's.
- Downloaded only when the owner presses Download in the shelf; hashed while streaming; a mismatch deletes it before anything is unpacked. Only bin/ffmpeg.exe is taken, to %LOCALAPPDATA%\Islet\tools\ffmpeg-9.0.2.
- The build is GPL; Islet runs it as a separate program and never ships or links it.
- Outputs never replace a file (FFmpeg -n plus Islet's free-name rule); a failed run deletes its half-written output.
- Not verified here: a real conversion. Running the downloaded binary was blocked in the build session, so the conversion test skips unless ISLET_TEST_FFMPEG points at an ffmpeg.exe. Owner check: Download, then convert tone.wav to MP3.

## 2026-11-05: Link previews are fetched on hover and kept in memory only (M9, TLS-26)
- The plan said previews would be cached in SQLite next to the clipboard item. They're kept in memory for the session instead (200 links): nothing about which pages the owner previewed outlives Islet, and a preview is cheap to fetch again.
- A fetch happens only after the pointer rests 0.4 s on a link row. http and https only; no cookies; 3 s; 1 MB per page and per picture; at most 3 redirects. Every connection re-checks the resolved address, so a public name that points at the router or this PC is refused.
- On by default (the owner chose the feature); Settings → Clipboard → Link previews turns it off.

## 2026-11-05: Phone link over HTTPS in the browser too; LocalSend v2.2 (M10)
- LocalSend's own browser mode uses plain HTTP because phone browsers reject self-signed certificates. SPEC PHN-06 asks for HTTPS. The owner chose HTTPS everywhere: the phone shows a one-time "not private" warning, and the PC shows the certificate's SHA-256 fingerprint to compare.
- LocalSend protocol v2.2 (read from localsend/protocol on 2026-11-05) on its default port 53317, only during a session the owner started. The same 6-digit PIN applies to LocalSend senders, and the owner accepts each LocalSend transfer on the PC.
- Kestrel runs in-process (shared framework), only during a session, bound to the private LAN address of a network Windows marks Private.

## 2026-11-05: LocalSend skipped (M10, PHN-01)
- Browser transfer (QR + PIN, both directions) worked on the owner's phone. LocalSend would save about 15 s per transfer and needs the app on the phone; the owner chose to skip it. Tasks 5 and 6 of the M10 plan were not built.
- Revisit: if the owner starts moving files often or installs LocalSend. The session, certificate and server already fit LocalSend's v2.2 API (HTTPS, a SHA-256 fingerprint, PIN on prepare-upload).

## 2026-11-05: M11 is Claude Code only; usage from transcripts; API-equivalent cost (M11)
- The owner uses Claude Code (and Antigravity, last used May 2026). Codex, Cursor, Antigravity, website and revenue widgets are not built.
- Usage comes from Claude Code's transcripts, reading only timestamp, model, message and request ids, usage and cwd; replies split across lines are counted once. No conversation text is read into Islet.
- Cost is shown as "API-equivalent" at list prices (the owner may be on a subscription). Prices as of 2026-10-06 from the Claude API docs; cache prices not stated for a model are derived (1.25×, 2×, 0.1× of input) and marked so; an override file can replace them.
- Warnings also cover the account's own 5-hour and 7-day limits (already read for the usage ring), with no setup.

## 2026-11-05: M12 (Pet v2) skipped
- The pet's personality, poses, reactions and bubbles were built earlier (the owner's "Pet v2" prototype). The rest of M12 (local AI chat through Ollama, personalities, voice, achievements, festival looks, outfits, gallery, stories, mini-games) was skipped by the owner after an honest comparison: it needs Ollama and model downloads, or new art for the Shin-chan sprites.
- Revisit: if the owner installs Ollama or wants festival looks or achievements later.

## 2026-11-05: Restore is applied at the next start (M14, PLT-15)
- Restoring while Islet runs would let a service write its old in-memory state back over the restored data on shutdown. Restore writes a marker, takes a "before restore" backup and restarts; the next start copies settings.json and the database (SQLite online backup) before anything opens them.
- Backups are settings.json plus a database copy, daily, newest 7 kept, in %LOCALAPPDATA%\Islet\backups\snapshots. Secrets stay in Credential Manager.

## 2026-11-05: Battery saver rules (M14, PLT-20)
- Auto (default): on battery below 20%, or while Windows Energy Saver is on. Also Always and Never.
- What changes: animation capped at 30 fps (render callbacks skipped, measured 32 a second), no visualizer, no ambient glow (an activity's own colour still shows, because it means something), the pet's idle animation at half pace, system readings half as often, and an 8 s ambient note.

## 2026-11-05: Wiping data uses a helper copy of Islet (M14, PLT-22)
- Islet can't delete its own open database and logs, so the wipe removes what lives outside the data folder first (hooks put back, Credential Manager entries, the startup entry), starts `Islet.exe --wipe-data <pid>`, and quits. The helper waits for that process to exit, deletes the folder and says so. It refuses any folder that isn't Islet's.
- Tested on temp folders only; it was never run on the owner's data.

## 2026-11-05: Error reports drop folder names (M14, PLT-11)
- A real export showed debug-build stack traces carry the source path, which contains the owner's name. The redactor now keeps only the file name for any drive or UNC path outside the profile, and also removes IP addresses (loopback kept), bearer tokens, key=value secrets, known key formats, JWTs and long random strings (agent session ids included).

## 2026-11-05: Velopack packaging (M14, PLT-12)
- Velopack 1.2.161 (MIT), vpk pinned as a local tool (dotnet-tools.json). packId Islet.App installs to %LOCALAPPDATA%\Islet.App, separate from the data folder, so updates and reinstalls keep everything.
- Self-contained win-x64. The sensor helper is published into the same folder and shares Islet's runtime (Islet's copies of shared libraries are the same or newer), which cut the package from 144 MB to 109 MB.
- The daily update check is a network feature and starts off; "Check for updates" in Settings > General works any time. While the repository is private, anonymous checks can't see its releases.
- `AppInfo.IsDebugBuild` became a property: as a const it made Release builds fail with "unreachable code".

## 2026-11-05: Open-source preparation (M14)
- MIT for Islet's code (as Sarthi AI); NOTICE.md lists what keeps its own licence. The Shin-chan sprites are not covered and must be removed, and purged from history, before the repository goes public; Pip is Islet's own.
- The pet tab reads "Pet" instead of "Shin" so no third-party name shows in the UI or screenshots. The pet character setting is unchanged.
- The Ollama probe was removed: nothing uses it since M12 was skipped.
- The README demo was made with /brag from real PrintWindow captures of the running app with fictional data (test track, test agent, sample shelf files); Controls, Calendar, Clipboard and the pet were left out because they show personal data or third-party characters.
