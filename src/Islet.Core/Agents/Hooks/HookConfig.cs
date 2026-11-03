using System.Text.Json;
using System.Text.Json.Nodes;

namespace Islet.Core.Agents.Hooks;

/// <summary>
/// AGT-18: Islet's entries in a Claude Code settings file. Adds or removes only entries whose
/// command is isletctl.exe; everything else in the file is kept as it was.
/// Decision events (PermissionRequest; PreToolUse for AskUserQuestion and ExitPlanMode) run
/// synchronously so Islet can answer; everything else is async and never slows the agent.
/// Async entries pass --async, so isletctl ignores the decision events the sync entry handles.
/// </summary>
public static class HookConfig
{
    public const string ExeName = "isletctl.exe";
    public const int DecisionTimeoutSeconds = 60;
    public const int AsyncTimeoutSeconds = 10;

    public static IReadOnlyList<string> AsyncEvents { get; } =
        ["SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "PostToolUseFailure", "Notification", "Stop", "StopFailure", "SessionEnd"];

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The settings file with Islet's hooks added (replacing any older Islet entries).</summary>
    public static string Connect(string? existingJson, string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        var root = ParseObject(existingJson);
        RemoveFrom(root);
        var hooks = root["hooks"] as JsonObject ?? [];
        root["hooks"] = hooks;

        Add(hooks, "PermissionRequest", matcher: null, Entry(exePath, isAsync: false));
        Add(hooks, "PreToolUse", "AskUserQuestion|ExitPlanMode", Entry(exePath, isAsync: false));
        foreach (var name in AsyncEvents)
        {
            Add(hooks, name, matcher: null, Entry(exePath, isAsync: true));
        }

        return root.ToJsonString(Indented);
    }

    /// <summary>The settings file without Islet's hooks; containers Islet emptied are removed too.</summary>
    public static string Disconnect(string json)
    {
        var root = ParseObject(json);
        RemoveFrom(root);
        return root.ToJsonString(Indented);
    }

    public static bool IsConnected(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        return ParseObject(json)["hooks"] is JsonObject hooks
            && hooks.Select(p => p.Value).OfType<JsonArray>()
                .SelectMany(groups => groups.OfType<JsonObject>())
                .SelectMany(group => group["hooks"] as JsonArray ?? [])
                .Any(IsIslet);
    }

    private static JsonObject Entry(string exePath, bool isAsync)
    {
        var args = new JsonArray("hook", "claude");
        if (isAsync)
        {
            args.Add((JsonNode)"--async");
        }

        var entry = new JsonObject
        {
            ["type"] = "command",
            ["command"] = exePath,
            ["args"] = args,
            ["timeout"] = isAsync ? AsyncTimeoutSeconds : DecisionTimeoutSeconds,
        };
        if (isAsync)
        {
            entry["async"] = true;
        }

        return entry;
    }

    private static void Add(JsonObject hooks, string eventName, string? matcher, JsonObject entry)
    {
        var groups = hooks[eventName] as JsonArray ?? [];
        hooks[eventName] = groups;
        var group = new JsonObject();
        if (matcher is not null)
        {
            group["matcher"] = matcher;
        }

        group["hooks"] = new JsonArray(entry);
        groups.Add((JsonNode)group);
    }

    private static void RemoveFrom(JsonObject root)
    {
        if (root["hooks"] is not JsonObject hooks)
        {
            return;
        }

        foreach (var (eventName, value) in hooks.ToList())
        {
            if (value is not JsonArray groups)
            {
                continue;
            }

            var changed = false;
            foreach (var group in groups.OfType<JsonObject>().ToList())
            {
                if (group["hooks"] is not JsonArray entries)
                {
                    continue;
                }

                foreach (var entry in entries.Where(IsIslet).ToList())
                {
                    entries.Remove(entry);
                    changed = true;
                }

                if (entries.Count == 0)
                {
                    groups.Remove(group);
                }
            }

            if (changed && groups.Count == 0)
            {
                hooks.Remove(eventName);
            }
        }

        if (hooks.Count == 0)
        {
            root.Remove("hooks");
        }
    }

    private static bool IsIslet(JsonNode? entry) =>
        entry is JsonObject o
        && o["command"] is JsonValue v
        && v.TryGetValue<string>(out var command)
        && string.Equals(Path.GetFileName(command.Trim('"')), ExeName, StringComparison.OrdinalIgnoreCase);

    private static JsonObject ParseObject(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        return JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
            ?? throw new FormatException("The settings file isn't a JSON object.");
    }
}
