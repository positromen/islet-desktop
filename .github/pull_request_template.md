## What and why
<!-- What does this change, and why is it needed? Link the issue: Closes #123 -->

## How it was tested
<!-- Tests added or updated. For the island, hotkeys or audio, say how you checked it in the real app. -->

## Checklist
- [ ] `dotnet build Islet.sln -c Debug -warnaserror`, the same for `-c Release`, and `dotnet test tests/Islet.Core.Tests` pass
- [ ] No new network request without its own switch in Settings > Network use (off by default)
- [ ] No secrets, clipboard contents or personal data in code, logs or screenshots
- [ ] Icon-only controls have an accessible name
- [ ] Screenshot attached for UI changes
