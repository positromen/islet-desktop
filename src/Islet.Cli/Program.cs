using System.IO.Pipes;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Islet.Cli;
using Islet.Core.Ipc;

// isletctl: scripts and agent hooks talk to Islet through this. Console output is this tool's
// interface. Rule for `hook`: never block or break an agent; any problem → exit 0, no output.

const string Usage = """
    Usage: isletctl <command>

    Commands:
      hook <agent>   Forward an agent hook event to Islet (used by Claude Code hooks; reads JSON on stdin)
      notify --title <text> [--body <text>] [--icon <name>] [--priority low|normal|high] [--sound <name>|none] [--template <name>]
                     Show a banner in the island (run "isletctl notify --help" for details)
      usage          Send Claude Code's usage (limits, context tokens) to the island; pipe a status line's JSON in
      agents status  List the settings files where Islet's hooks are connected
      agents connect --project <folder> [--yes]
                     Show (and with --yes, write) Islet's hooks in <folder>\.claude\settings.local.json
      agents disconnect --all
                     Remove Islet's hooks everywhere (restores each file if it wasn't edited since)
      version        Print the isletctl version
      help           Show this help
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
    case "hook":
        await Hook.RunAsync(args.Length > 1 && !args[1].StartsWith('-') ? args[1] : "claude", args.Contains("--async"));
        return 0;
    case "usage":
        await UsageCommand.RunAsync();
        return 0;
    case "agents":
        return Agents.Run(args.Skip(1).ToArray());
    case "notify" when args.Length == 2 && args[1] is "--help" or "-h":
        Console.Out.WriteLine(Islet.Core.Notifications.NotifyCommand.Usage);
        return 0;
    case "notify":
        return await Notify.RunAsync(args.Skip(1).ToArray());
    default:
        Console.Error.WriteLine($"Unknown command \"{args[0]}\". Run \"isletctl help\" to see the commands.");
        return 2;
}

namespace Islet.Cli
{
    internal static class Hook
    {
        // Claude Code's hook timeout is 60 s; answer a little before it.
        private const int DecisionWaitMs = 57_000;
        private const int ConnectMs = 15;

        /// <summary>
        /// Forwards one hook event. From an async hook entry (<paramref name="isAsync"/>) Claude Code
        /// ignores the output, so decision events are left to the sync entry (otherwise two cards).
        /// </summary>
        public static async Task RunAsync(string agent, bool isAsync)
        {
            try
            {
                using var stdin = Console.OpenStandardInput();
                using var reader = new StreamReader(stdin, Encoding.UTF8);
                var payload = await reader.ReadToEndAsync();

                // Cheapest check first: no pipe = Islet isn't running (budget: exit in under 30 ms).
                if (payload.Length == 0 || !File.Exists($@"\\.\pipe\{IpcProtocol.PipeName}") || (isAsync && IsDecisionEvent(payload)))
                {
                    return;
                }

                if (IpcToken.Load(IpcToken.DefaultPath) is not { } token)
                {
                    return; // Islet never ran here.
                }

                var wantsDecision = IsDecisionEvent(payload);
                await using var pipe = new NamedPipeClientStream(".", IpcProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                try
                {
                    await pipe.ConnectAsync(ConnectMs);
                }
                catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
                {
                    return; // Islet isn't running: let the agent carry on.
                }

                using var cts = new CancellationTokenSource(wantsDecision ? DecisionWaitMs : 2_000);
                var request = new IpcRequest(token, IpcProtocol.HookKind, agent, payload, wantsDecision, DecisionWaitMs, Ancestry.Current());
                await IpcProtocol.WriteAsync(pipe, request, cts.Token);
                var response = await IpcProtocol.ReadResponseAsync(pipe, cts.Token);
                if (response is { Ok: true, Stdout: { Length: > 0 } stdout })
                {
                    Console.Out.Write(stdout);
                    Console.Out.Flush();
                }
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException or InvalidDataException or UnauthorizedAccessException)
            {
                // Silent by design: no decision, the normal Claude Code flow continues.
            }
        }

        /// <summary>
        /// PermissionRequest, and PreToolUse for AskUserQuestion / ExitPlanMode, wait for the owner.
        /// A cheap top-level scan; the full parse happens in Islet.
        /// </summary>
        internal static bool IsDecisionEvent(string json)
        {
            string? eventName = null;
            string? toolName = null;
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
            var depth = 0;
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject or JsonTokenType.StartArray:
                        depth++;
                        break;
                    case JsonTokenType.EndObject or JsonTokenType.EndArray:
                        depth--;
                        break;
                    case JsonTokenType.PropertyName when depth == 1:
                        var name = reader.GetString();
                        reader.Read();
                        if (reader.TokenType == JsonTokenType.String)
                        {
                            if (name == "hook_event_name")
                            {
                                eventName = reader.GetString();
                            }
                            else if (name == "tool_name")
                            {
                                toolName = reader.GetString();
                            }
                        }
                        else if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                        {
                            reader.Skip();
                        }

                        break;
                    default:
                        break;
                }
            }

            return eventName == "PermissionRequest"
                || (eventName == "PreToolUse" && toolName is "AskUserQuestion" or "ExitPlanMode");
        }
    }

    internal static class Agents
    {
        public static int Run(string[] args)
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Islet");
            var self = Environment.ProcessPath ?? Path.Combine(root, "bin", "isletctl.exe");
            var connector = new Islet.Core.Agents.Hooks.HookConnector(Path.Combine(root, "agent-connections.json"), self, TimeProvider.System);
            switch (args)
            {
                case ["status"]:
                    var connections = connector.Connections;
                    Console.Out.WriteLine(connections.Count == 0 ? "Islet's hooks aren't connected anywhere." : $"Connected in {connections.Count} place(s):");
                    foreach (var c in connections)
                    {
                        Console.Out.WriteLine($"  {c.Scope,-8} {c.TargetPath}");
                    }

                    return 0;
                case ["connect", "--project", var folder, .. var rest]:
                    var bin = Path.Combine(root, "bin", "isletctl.exe");
                    var projectConnector = new Islet.Core.Agents.Hooks.HookConnector(Path.Combine(root, "agent-connections.json"), bin, TimeProvider.System);
                    var preview = projectConnector.Preview(Islet.Core.Agents.Hooks.HookConnector.ProjectSettingsPath(Path.GetFullPath(folder)));
                    Console.Out.WriteLine(preview.TargetPath);
                    foreach (var line in preview.Diff)
                    {
                        Console.Out.WriteLine(line.ToString());
                    }

                    if (!rest.Contains("--yes"))
                    {
                        Console.Out.WriteLine("Nothing written. Run again with --yes to connect.");
                        return 0;
                    }

                    var connection = projectConnector.Connect(preview, Islet.Core.Agents.Hooks.HookScope.Project);
                    Console.Out.WriteLine(connection.BackupPath is { } backup ? $"Connected. Backup: {backup}" : "Connected.");
                    return 0;
                case ["disconnect", "--all"]:
                    foreach (var c in connector.Connections)
                    {
                        var result = connector.Disconnect(c);
                        Console.Out.WriteLine($"  {result,-11} {c.TargetPath}");
                    }

                    Console.Out.WriteLine("Islet's hooks are disconnected.");
                    return 0;
                default:
                    Console.Error.WriteLine("Usage: isletctl agents status | connect --project <folder> [--yes] | disconnect --all");
                    return 2;
            }
        }
    }
}
