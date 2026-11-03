using System.Reflection;

// isletctl: scripts and agent hooks talk to Islet through this. M0 ships version and help;
// hook, notify, activity, settings and agents arrive with their milestones (M3, M7, M13).
// Console output is this tool's interface, so writing to stdout/stderr is intended here.

const string Usage = """
    Usage: isletctl <command>

    Commands:
      version    Print the isletctl version
      help       Show this help

    More commands (hook, notify, activity, settings, agents) arrive in later versions.
    """;

var command = args.Length == 0 ? "help" : args[0].ToLowerInvariant();
switch (command)
{
    case "help" or "-h" or "--help" or "/?":
        Console.Out.WriteLine(Usage);
        return 0;
    case "version" or "--version" or "-v":
        var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
        Console.Out.WriteLine($"isletctl {version}");
        return 0;
    default:
        Console.Error.WriteLine($"Unknown command \"{args[0]}\". Run \"isletctl help\" to see the commands.");
        return 2;
}
