using System.Globalization;

namespace Islet.Core;

/// <summary>Command-line switches for Islet.exe.</summary>
public sealed record StartupOptions
{
    public const string BackgroundSwitch = "--background";
    public const string SafeModeSwitch = "--safe-mode";
    public const string OpenSettingsSwitch = "--open-settings";
    public const string QuitSwitch = "--quit";
    public const string WaitForPidSwitch = "--wait-for-pid";
    public const string WipeDataSwitch = "--wipe-data";
    public const string DevCrashSwitch = "--dev-crash";
    public const string DevPipSheetSwitch = "--dev-pip-sheet";
    public const string DevPetSheetSwitch = "--dev-pet-sheet";
    public const string FindPetSwitch = "--find-pet";
    public const string DevSwitch = "--dev";

    /// <summary>Started by Windows at sign-in: tray only, honour the start delay.</summary>
    public bool Background { get; init; }

    /// <summary>PLT-21: software rendering, no effects or animations.</summary>
    public bool SafeMode { get; init; }

    public bool OpenSettings { get; init; }

    /// <summary>"--open-settings agents": open on the Agents page.</summary>
    public bool OpenAgentSettings { get; init; }

    /// <summary>"--open-settings pet": open on the Pet page.</summary>
    public bool OpenPetSettings { get; init; }

    /// <summary>"--open-settings controls": open on the Controls page.</summary>
    public bool OpenControlsSettings { get; init; }

    /// <summary>"--open-settings status": open on the Status page.</summary>
    public bool OpenStatusSettings { get; init; }

    /// <summary>"--open-settings history": open on the History page.</summary>
    public bool OpenHistorySettings { get; init; }

    /// <summary>"--open-settings calendar": open on the Calendar page.</summary>
    public bool OpenCalendarSettings { get; init; }

    /// <summary>"--open-settings notifications": open on the Notifications page.</summary>
    public bool OpenNotificationSettings { get; init; }

    /// <summary>PET-09: asks the running instance to bring the pet next to the pointer (scripts, a desktop shortcut).</summary>
    public bool FindPet { get; init; }

    /// <summary>Asks the running instance to quit (used by scripts/stop.ps1).</summary>
    public bool Quit { get; init; }

    /// <summary>After a crash restart: wait for the old process to exit before taking the single-instance lock.</summary>
    public int? WaitForPid { get; init; }

    /// <summary>PLT-22: the helper started by "Wipe all Islet data": wait for this Islet to exit, then delete the data folder.</summary>
    public int? WipeDataAfterPid { get; init; }

    /// <summary>DEBUG builds only: asks the running instance to crash, so scripts can test the crash handler.</summary>
    public bool DevCrash { get; init; }

    /// <summary>DEBUG builds only: run one developer-menu action in the running instance (DeveloperActions ids).</summary>
    public string? DevAction { get; init; }

    /// <summary>DEBUG builds only: render Pip's expression sheet to this PNG and exit.</summary>
    public string? DevPipSheet { get; init; }

    /// <summary>DEBUG: render every Shin-chan pose to this PNG and exit.</summary>
    public string? DevPetSheet { get; init; }

    public static StartupOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var options = new StartupOptions();
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case BackgroundSwitch:
                    options = options with { Background = true };
                    break;
                case SafeModeSwitch:
                    options = options with { SafeMode = true };
                    break;
                case OpenSettingsSwitch:
                    options = options with { OpenSettings = true };
                    if (i + 1 < args.Count && string.Equals(args[i + 1], "agents", StringComparison.OrdinalIgnoreCase))
                    {
                        options = options with { OpenAgentSettings = true };
                        i++;
                    }
                    else if (i + 1 < args.Count && string.Equals(args[i + 1], "pet", StringComparison.OrdinalIgnoreCase))
                    {
                        options = options with { OpenPetSettings = true };
                        i++;
                    }
                    else if (i + 1 < args.Count && string.Equals(args[i + 1], "controls", StringComparison.OrdinalIgnoreCase))
                    {
                        options = options with { OpenControlsSettings = true };
                        i++;
                    }
                    else if (i + 1 < args.Count && string.Equals(args[i + 1], "status", StringComparison.OrdinalIgnoreCase))
                    {
                        options = options with { OpenStatusSettings = true };
                        i++;
                    }
                    else if (i + 1 < args.Count && string.Equals(args[i + 1], "history", StringComparison.OrdinalIgnoreCase))
                    {
                        options = options with { OpenHistorySettings = true };
                        i++;
                    }
                    else if (i + 1 < args.Count && string.Equals(args[i + 1], "calendar", StringComparison.OrdinalIgnoreCase))
                    {
                        options = options with { OpenCalendarSettings = true };
                        i++;
                    }
                    else if (i + 1 < args.Count && string.Equals(args[i + 1], "notifications", StringComparison.OrdinalIgnoreCase))
                    {
                        options = options with { OpenNotificationSettings = true };
                        i++;
                    }

                    break;
                case FindPetSwitch:
                    options = options with { FindPet = true };
                    break;
                case QuitSwitch:
                    options = options with { Quit = true };
                    break;
                case DevCrashSwitch:
                    options = options with { DevCrash = true };
                    break;
                case DevSwitch when i + 1 < args.Count:
                    options = options with { DevAction = args[i + 1] };
                    i++;
                    break;
                case DevPetSheetSwitch when i + 1 < args.Count:
                    options = options with { DevPetSheet = args[i + 1] };
                    i++;
                    break;
                case DevPipSheetSwitch when i + 1 < args.Count:
                    options = options with { DevPipSheet = args[i + 1] };
                    i++;
                    break;
                case WipeDataSwitch when i + 1 < args.Count
                    && int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var wipeAfter):
                    options = options with { WipeDataAfterPid = wipeAfter };
                    i++;
                    break;
                case WaitForPidSwitch when i + 1 < args.Count
                    && int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var pid):
                    options = options with { WaitForPid = pid };
                    i++;
                    break;
                default:
                    break;
            }
        }

        return options;
    }
}
