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
