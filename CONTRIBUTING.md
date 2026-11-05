# Contributing to Islet

Thanks for helping. Bug reports, fixes and new features are all welcome.

## Before you start
- For anything bigger than a small fix, open an issue first so we can agree on the approach.
- Islet is local-first. A change must never send data anywhere without its own switch in
  Settings > Network use (off by default), log clipboard contents, keystrokes or tokens, or store a
  secret outside Windows Credential Manager.
- Idle cost matters: an idle island does no work. Timers, hooks and watchers run only while a
  feature that needs them is on and visible.

## Set up (about 10 minutes)
1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows 10 2004+ or Windows 11.
2. Fork and clone the repository.
3. Build and run:
   ```powershell
   dotnet build Islet.sln -c Debug
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts/run.ps1
   ```
   Debug builds add a **Developer** menu to the tray icon, and `Islet.exe --dev <action>` runs the same
   actions from a terminal, which is handy for staging a state without clicking.

## Layout
- `src/Islet.Core`: rules and storage with no UI (settings, SQLite migrations, rankers, parsers). Most tests live here.
- `src/Islet.Platform`: Windows APIs (CsWin32 P/Invoke, WinRT, WMI) behind small classes.
- `src/Islet.App`: the WPF app: the island, its tabs, Settings, tray, windows.
- `src/Islet.Cli`: `isletctl`, the NativeAOT bridge that Claude Code hooks call.
- `src/Islet.SensorHelper`: the optional elevated helper for CPU temperature and power.

## Conventions
- **Test first for logic.** Pure rules get xUnit tests in `tests/Islet.Core.Tests` (Shouldly asserts,
  `FakeTimeProvider` for time). Don't call live services from tests.
- **Warnings are errors.** Builds use `-warnaserror` with the analyzers in `Directory.Build.props`.
- **WPF:** never re-add a cached element to a new parent; cache data and build new elements.
  Check real focus with the Win32 foreground window, not `Window.IsActive`.
- **Accessibility:** every icon-only control gets an `AutomationProperties.Name`.
- Match the surrounding style: small classes, comments that explain *why*, no dead code.

## Before opening a pull request
These must pass:

```powershell
dotnet build Islet.sln -c Debug -warnaserror
dotnet build Islet.sln -c Release -warnaserror
dotnet test tests/Islet.Core.Tests
```

Then:
- Describe what changed and why, and link the issue.
- Include a screenshot for UI changes.
- Say how you tested anything that only shows up in the real app (hotkeys, the island, audio).

## Commit messages
Use the imperative mood and say what the change does: `Add a battery saver`, not `added saver`.
Keep the first line under about 70 characters and explain the reason in the body.

## License
By contributing, you agree that your contributions are licensed under the [MIT License](LICENSE).
