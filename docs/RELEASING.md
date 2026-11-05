# Releasing Islet

Islet ships as a Velopack installer and update feed on GitHub Releases. Building a package needs no
secrets. Publishing one is a deliberate step done by the maintainer.

## Build the package (about 5 minutes)

1. Bump nothing by hand: the version comes from the command line.
2. Run `./scripts/package.ps1 -Version 0.2.0` from the repository root.
3. Check `artifacts/releases`:
   - `Islet.App-win-Setup.exe`: the installer to download.
   - `Islet.App-0.2.0-full.nupkg`: the full package, plus `-delta.nupkg` when the previous release is in the same folder.
   - `releases.win.json`: the feed Islet reads.

isletctl.exe is built with NativeAOT, which needs the Visual Studio C++ build tools (see `scripts/publish-cli.ps1`).

## Test an update before publishing (about 10 minutes)

1. Install the older version's `Setup.exe` and change a few settings.
2. Build the new version into the same `artifacts/releases` folder.
3. Start Islet. In Settings > General, press **Check for updates**. (Local feeds can be tested with `dotnet vpk` and a file source too.)
4. Confirm that the settings, clipboard history and shelf are still there after the restart.

The install lives in `%LOCALAPPDATA%\Islet.App`; data lives in `%LOCALAPPDATA%\Islet`. Updating and
uninstalling never touch the data folder. Settings > Diagnostics > **Wipe all Islet data** removes it.

## Publish (maintainer only)

1. Create a GitHub token that can write releases to this repository, and keep it out of the repo.
2. Run:
   ```powershell
   dotnet vpk upload github --repoUrl https://github.com/positromen/islet-desktop `
     --outputDir artifacts/releases --publish --releaseName "Islet 0.2.0" --tag v0.2.0 --token <token>
   ```
3. Installed copies find the release with **Check for updates**, or once a day if the owner turned
   that on in Settings > Network use.

While the repository is private, anonymous update checks can't see its releases. Updates start
working for everyone once it's public.
