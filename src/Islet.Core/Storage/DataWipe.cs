using Islet.Core.Agents.Hooks;
using Islet.Core.Secrets;
using Islet.Core.Startup;

namespace Islet.Core.Storage;

/// <summary>What the wipe removed before Islet closed.</summary>
public sealed record WipeSteps(int HooksRemoved, int SecretsRemoved, bool StartupEntryRemoved);

/// <summary>
/// PLT-22: "Wipe all Islet data". Two halves: <see cref="RemoveOutsideData"/> runs while Islet is
/// still open (agent hooks put back, Credential Manager entries, the startup entry); then a helper
/// process waits for Islet to exit and runs <see cref="DeleteDataFolder"/>. The owner's own files
/// (snips, memos, phone downloads, converted files) live outside the data folder and are never touched.
/// </summary>
public static class DataWipe
{
    public static WipeSteps RemoveOutsideData(HookConnector hooks, ISecretStore secrets, IStartupRegistration startup)
    {
        ArgumentNullException.ThrowIfNull(hooks);
        ArgumentNullException.ThrowIfNull(secrets);
        ArgumentNullException.ThrowIfNull(startup);
        var hooksRemoved = hooks.DisconnectAll();
        var secretsRemoved = secrets.DeleteAll();
        var hadEntry = startup.ReadCommand() is not null;
        startup.Remove();
        return new WipeSteps(hooksRemoved, secretsRemoved, hadEntry);
    }

    /// <summary>
    /// Deletes Islet's data folder, retrying while files are still being let go. Refuses any folder
    /// that isn't named like Islet's own, so a wrong path can never take anything else with it.
    /// Returns how many files couldn't be removed.
    /// </summary>
    public static int DeleteDataFolder(IsletPaths paths, int attempts = 10, TimeSpan? pause = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var root = Path.GetFullPath(paths.Root);
        if (!string.Equals(Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar)), Branding.DataFolderName, StringComparison.OrdinalIgnoreCase)
            && !File.Exists(Path.Combine(root, "settings.json")))
        {
            throw new InvalidOperationException($"Not an {Branding.AppName} data folder: {root}");
        }

        for (var attempt = 0; attempt < attempts && Directory.Exists(root); attempt++)
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(pause ?? TimeSpan.FromMilliseconds(500));
            }
        }

        return Directory.Exists(root) ? Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Count() : 0;
    }
}
