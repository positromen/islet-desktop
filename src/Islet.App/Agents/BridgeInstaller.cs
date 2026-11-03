using System.IO;
using System.Security.Cryptography;
using Islet.Core;
using Microsoft.Extensions.Logging;

namespace Islet.App.Agents;

/// <summary>
/// SPEC §3.7: agent hooks point at a stable copy of isletctl.exe in %LOCALAPPDATA%\Islet\bin, so
/// moving or updating Islet never breaks them. Refreshed whenever the bundled copy changes.
/// </summary>
public sealed class BridgeInstaller(IsletPaths paths, ILogger<BridgeInstaller> logger)
{
    public string StablePath => Path.Combine(paths.Bin, "isletctl.exe");

    /// <summary>Copies the bundled isletctl.exe when it differs. Returns false when none was found.</summary>
    public bool EnsureInstalled()
    {
        var source = FindBundled();
        if (source is null)
        {
            logger.LogWarning("isletctl.exe not found next to Islet; agent hooks can't be connected yet");
            return File.Exists(StablePath);
        }

        try
        {
            if (File.Exists(StablePath) && Hash(StablePath) == Hash(source))
            {
                return true;
            }

            Directory.CreateDirectory(paths.Bin);
            var temp = StablePath + ".tmp";
            File.Copy(source, temp, overwrite: true);
            File.Move(temp, StablePath, overwrite: true);
            logger.LogInformation("isletctl.exe installed to the Islet bin folder");
            return true;
        }
        catch (IOException ex)
        {
            // In use by a running hook right now; the next start refreshes it.
            logger.LogInformation(ex, "isletctl.exe is busy; keeping the current copy");
            return File.Exists(StablePath);
        }
    }

    private static string? FindBundled()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "isletctl.exe");
        if (File.Exists(beside))
        {
            return beside;
        }

#if DEBUG
        // Development: the NativeAOT publish output (scripts/publish-cli.ps1).
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Islet.sln")))
        {
            dir = dir.Parent;
        }

        var dev = dir is null ? null : Path.Combine(dir.FullName, @"src\Islet.Cli\bin\Release\net10.0-windows\win-x64\publish\isletctl.exe");
        return dev is not null && File.Exists(dev) ? dev : null;
#else
        return null;
#endif
    }

    private static string Hash(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
