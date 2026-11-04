# Islet

A Windows 11 desktop companion: an island at the edge of the screen for music, quick controls,
system status, calendar and AI coding agents, a desktop pet, and everyday tools (clipboard history,
snip and edit, OCR, colour picker, draw on screen, calculator and converters).

Local-first and light: about 90 MB of memory and under 1% CPU when idle.

## Status
Milestones M0 to M8 of 14 are built. The plan is in [docs/SPEC.md](docs/SPEC.md) and progress in
[docs/PROGRESS.md](docs/PROGRESS.md).

## Build and run
Needs Windows 10 2004 or later (Windows 11 recommended) and the .NET 10 SDK.

```
dotnet build Islet.sln -c Debug
dotnet test Islet.sln
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/run.ps1
```

## Shortcuts
| Shortcut | What it does |
|---|---|
| Ctrl+Alt+I | Show or hide the island |
| Ctrl+Alt+V | Clipboard history |
| Ctrl+Alt+X | Snip or screenshot, then edit |
| Ctrl+Alt+O | Read the text in a region |
| Ctrl+Alt+C | Colour picker |
| Ctrl+Alt+D | Draw on screen |
| Ctrl+Alt+K | Keep the PC awake |
| Ctrl+Alt+P | Find the pet |

## Privacy
Nothing leaves the PC except what a feature needs and says so: currency rates, the calendar feeds
you add, and your Claude usage (read with your own Claude Code sign-in, sent only to
api.anthropic.com). Clipboard history is encrypted, and copies marked private (password managers)
are never saved.

## Licence
Not chosen yet. The Shin-chan pet sprites in `src/Islet.App/Assets/Pets/shinchan*` are fan art of
a copyrighted character and are for personal use only; replace them before any public release.
Fonts and icons keep their own licences (see `src/Islet.App/Assets/Fonts`).
