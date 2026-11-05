<div align="center">

<img src="src/Islet.App/Assets/islet.png" width="88" alt="Islet logo" />

# Islet

**A dynamic island for the Windows 11 desktop.**
Music, system status, a type-to-launch box, quick tools and your Claude Code agents, in one pill at
the top of the screen. Local-first, no account, no telemetry.

[![License: MIT](https://img.shields.io/badge/license-MIT-22c55e.svg)](LICENSE)
![Platform: Windows 10 2004+ and 11](https://img.shields.io/badge/platform-Windows%2010%202004%2B%20%7C%2011-0ea5e9.svg)
![.NET 10](https://img.shields.io/badge/.NET-10-512bd4.svg)
![WPF](https://img.shields.io/badge/UI-WPF-2fd3c0.svg)

<a href="docs/demo/islet-demo.mp4"><img src="docs/demo/islet-demo.gif" width="860" alt="Islet demo: the pill opens into a now-playing banner, then the Status tab, typing a search in the Tools tab, a Claude Code agent finishing and the file shelf" /></a>

<sub>20-second demo with sample data · <a href="docs/demo/islet-demo.mp4">watch it in full quality with sound</a></sub>

</div>

## Contents
- [Features](#features)
- [Privacy](#privacy)
- [Performance](#performance)
- [Install](#install)
- [Using Islet](#using-islet)
- [Build from source](#build-from-source)
- [Architecture](#architecture)
- [Contributing](#contributing)
- [License](#license)

## Features
- **The island.** A pill at the top of the screen that peeks on hover and opens on click into tabs:
  Music, Agents, Controls, Status, Pet, Calendar, Tools and Shelf. Notch, capsule or minimal style,
  dark or light, an accent from your wallpaper or album art. It hides in full-screen apps and can
  follow the window you're using to another monitor.
- **Music.** Now playing from any app that talks to Windows media controls (Spotify, browsers, media
  players), with artwork, controls, an audio visualizer and optional synced lyrics.
- **Claude Code agents.** See every session working, approve or deny tool permissions from the
  island, and get a banner when an agent finishes or fails. A usage view shows tokens and
  API-equivalent cost by model and project, with 70% and 90% warnings for your 5-hour and weekly
  limits.
- **System status.** CPU, GPU, memory, network, disks and top apps, a dashboard with history charts,
  and readings beside the pill if you want them.
- **Controls.** Volume per app, brightness, Wi-Fi and Bluetooth, battery, and alerts when headphones
  or a USB drive connect.
- **Calendar.** Your Google or Outlook calendar (read-only links), a countdown to the next meeting and
  one-click join links.
- **Tools.** Type in the island to launch apps, open settings pages, do sums, convert units and
  currencies, or make a QR code. Clipboard history (encrypted), snip and edit, read text from the
  screen (OCR), colour picker, draw on screen, timers, keep awake, voice memos and a wallpaper picker.
- **Shelf.** Drop files on the island to keep them for later, drag them out where you need them,
  convert images, audio and video, or send them to your phone.
- **Phone link.** Send files between your PC and phone over your own Wi-Fi from the phone's browser,
  encrypted and protected by a PIN. No app or cloud.
- **A desktop pet** that reacts to what happens on your PC.
- **Yours to arrange.** Change every shortcut, reorder or hide tabs, and restore settings from the
  daily backups.

<table>
  <tr>
    <td><img src="docs/screenshots/island-status.png" alt="The Status tab: CPU, GPU, memory, network and top apps" /></td>
    <td><img src="docs/screenshots/island-launcher.png" alt="The Tools tab after typing note: Notepad, OneNote and Sticky Notes" /></td>
  </tr>
  <tr>
    <td><img src="docs/screenshots/island-shelf.png" alt="The Shelf tab holding three files and a folder" /></td>
    <td><img src="docs/screenshots/island-tools.png" alt="The Tools tab: snip, OCR, colour, draw, clipboard, keep awake, QR, memos, wallpaper and phone" /></td>
  </tr>
</table>

## Privacy
- **Local-first.** No account, no server of ours and no telemetry. Settings, history and logs stay in
  `%LOCALAPPDATA%\Islet`.
- **Every network feature has its own switch.** Synced lyrics (lrclib.net) and the daily update
  check (GitHub) start off. Link previews in clipboard history fetch a page only when you rest the
  pointer on a link, never from private or local addresses, and can be turned off in Settings >
  Clipboard. Calendar links you add are fetched from your calendar provider, and Claude usage is read
  with your own Claude Code sign-in and sent only to api.anthropic.com. The phone link stays on your
  Wi-Fi.
- **Secrets stay in Windows.** Calendar addresses and keys live in Windows Credential Manager, never
  in settings, logs or backups. Clipboard history is encrypted, and copies that password managers mark
  as private are never saved.
- **Your data, your call.** Settings > Diagnostics exports a redacted error report (names, folders,
  IP addresses and keys removed) that stays on your PC, and **Wipe all Islet data** removes everything
  Islet stored, including its Credential Manager entries, the startup entry and the Claude Code hooks.

<img src="docs/screenshots/settings-backups.png" width="760" alt="Settings: daily backups with restore" />

## Performance
Measured on the development laptop (Windows 11, 16 logical cores, 1920×1080 at 125%):
- **Idle CPU under 1%:** 0.70% of the machine over 60 s with the island visible.
- **Memory:** about 150 to 180 MB private in discrete-GPU mode, most of it the GPU driver that Windows
  loads into every app; Islet's own managed heap is about 10 MB.
- **Start:** about 1.1 s warm.
- **Battery saver:** below 20% on battery, or with Windows Energy Saver on, animation drops to
  30 fps, the visualizer and glow turn off and readings slow down.

## Install
1. Download `Islet.App-win-Setup.exe` from [Releases](https://github.com/positromen/islet-desktop/releases).
2. Run it. Islet installs for your user only, with no admin rights, and starts in the tray.
   Windows SmartScreen may warn about an unsigned app; choose **More info > Run anyway**.
3. Updates: Settings > General > **Check for updates**. Your settings are kept.

Requirements: Windows 10 2004 or later (Windows 11 recommended), 64-bit.

## Using Islet
Hover the pill to peek, click to open, double-click to pin it open. Middle-click plays or pauses music.

| Shortcut | What it does |
|---|---|
| Ctrl+Alt+I | Show or hide the island |
| Ctrl+Alt+L | Search apps and calculate (Tools box) |
| Ctrl+Alt+V | Clipboard history |
| Ctrl+Alt+X | Snip or screenshot, then edit |
| Ctrl+Alt+O | Read the text in a region |
| Ctrl+Alt+C | Colour picker |
| Ctrl+Alt+D | Draw on screen |
| Ctrl+Alt+K | Keep the PC awake |
| Ctrl+Alt+P | Find the pet |

Change any of them in Settings > Shortcuts; Islet checks that no other app already uses the keys.
To connect Claude Code, open Settings > Agents and press **Connect**: Islet shows the exact change to
your Claude settings before writing it and keeps a backup.

## Build from source
Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows.

```powershell
dotnet build Islet.sln -c Debug
dotnet test tests/Islet.Core.Tests
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/run.ps1
```

`scripts/package.ps1 -Version 0.2.0` builds the installer and update packages; see
[docs/RELEASING.md](docs/RELEASING.md).

## Architecture
- **Islet.Core:** rules and storage with no UI: settings with migrations, SQLite, rankers, parsers,
  usage maths. Its 850 tests cover most of the logic.
- **Islet.Platform:** Windows APIs behind small classes (CsWin32 P/Invoke, WinRT media and power, WMI).
- **Islet.App:** the WPF app (WPF-UI for the conventional windows; the island is custom-drawn), hosted
  with Microsoft.Extensions.Hosting.
- **isletctl:** a NativeAOT command-line bridge that Claude Code hooks call; it talks to Islet over a
  named pipe.
- **Islet.SensorHelper:** an optional helper, started only with your permission, for CPU temperature
  and power.

Design notes and decisions are in [docs/DECISIONS.md](docs/DECISIONS.md) and progress in
[docs/PROGRESS.md](docs/PROGRESS.md).

## Contributing
Issues and pull requests are welcome; start with [CONTRIBUTING.md](CONTRIBUTING.md). Please report
security problems privately ([SECURITY.md](SECURITY.md)). Everyone taking part follows the
[Code of Conduct](CODE_OF_CONDUCT.md).

## License
[MIT](LICENSE) © 2026 Siddhesh Sakle. Fonts, icons and libraries keep their own licences; see
[NOTICE.md](NOTICE.md).
