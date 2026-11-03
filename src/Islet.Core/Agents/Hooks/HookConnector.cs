using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Islet.Core.Agents.Hooks;

public enum HookScope
{
    /// <summary>One project: &lt;folder&gt;/.claude/settings.local.json (the sandbox during development).</summary>
    Project,

    /// <summary>Every Claude Code session: ~/.claude/settings.json. Needs the owner's consent.</summary>
    User,
}

public enum DisconnectResult
{
    /// <summary>The file was untouched since Connect: the original bytes are back (or the file is gone again).</summary>
    Restored,

    /// <summary>The file changed since Connect: only Islet's entries were removed.</summary>
    Removed,

    /// <summary>The file or Islet's entries were already gone.</summary>
    AlreadyGone,
}

public sealed record HookConnection(string Agent, HookScope Scope, string TargetPath, string? BackupPath, bool CreatedFile, string WrittenHash, DateTimeOffset ConnectedAt);

/// <summary>What Connect will write, shown to the owner before anything changes.</summary>
public sealed record HookPreview(string TargetPath, string? Before, string After, IReadOnlyList<DiffLine> Diff);

/// <summary>
/// AGT-18: connects and disconnects Claude Code hooks with a backup, a diff preview and atomic
/// writes. Remembers each connection (path, backup, hash of what it wrote) so Disconnect can put
/// the original file back byte for byte when nobody edited it since.
/// </summary>
public sealed class HookConnector(string stateFile, string exePath, TimeProvider time)
{
    public const string Agent = "claude";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static string UserSettingsPath(string home) => Path.Combine(home, ".claude", "settings.json");

    public static string ProjectSettingsPath(string folder) => Path.Combine(folder, ".claude", "settings.local.json");

    public IReadOnlyList<HookConnection> Connections => Load();

    public HookPreview Preview(string targetPath)
    {
        var before = File.Exists(targetPath) ? File.ReadAllText(targetPath, Utf8) : null;
        var after = HookConfig.Connect(before, exePath) + "\n";
        return new HookPreview(targetPath, before, after, LineDiff.Compute(before, after));
    }

    /// <summary>Writes exactly what <paramref name="preview"/> showed; refuses if the file changed since.</summary>
    public HookConnection Connect(HookPreview preview, HookScope scope)
    {
        ArgumentNullException.ThrowIfNull(preview);
        var target = preview.TargetPath;
        var current = File.Exists(target) ? File.ReadAllText(target, Utf8) : null;
        if (current != preview.Before)
        {
            throw new InvalidOperationException("The settings file changed after the preview. Preview it again.");
        }

        // Reconnecting: keep the first backup, which holds the owner's original file.
        var existing = Load().FirstOrDefault(c => SamePath(c.TargetPath, target));
        string? backup = existing?.BackupPath;
        var created = existing?.CreatedFile ?? current is null;
        if (existing is null && current is not null)
        {
            backup = $"{target}.islet-backup-{time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
            File.Copy(target, backup, overwrite: false);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        WriteAtomic(target, preview.After);
        var connection = new HookConnection(Agent, scope, target, backup, created, Hash(preview.After), time.GetUtcNow());
        Save([.. Load().Where(c => !SamePath(c.TargetPath, target)), connection]);
        return connection;
    }

    public DisconnectResult Disconnect(HookConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var target = connection.TargetPath;
        var result = DisconnectResult.AlreadyGone;
        if (File.Exists(target))
        {
            var current = File.ReadAllText(target, Utf8);
            if (Hash(current) == connection.WrittenHash)
            {
                // Untouched since Connect: put the original back exactly.
                if (connection.BackupPath is { } backup && File.Exists(backup))
                {
                    WriteAtomic(target, File.ReadAllBytes(backup));
                    File.Delete(backup);
                }
                else if (connection.CreatedFile)
                {
                    File.Delete(target);
                }

                result = DisconnectResult.Restored;
            }
            else if (HookConfig.IsConnected(current))
            {
                WriteAtomic(target, HookConfig.Disconnect(current) + "\n");
                result = DisconnectResult.Removed;
            }
        }

        Save([.. Load().Where(c => !SamePath(c.TargetPath, target))]);
        return result;
    }

    public int DisconnectAll()
    {
        var all = Load();
        foreach (var connection in all)
        {
            Disconnect(connection);
        }

        return all.Count;
    }

    private static void WriteAtomic(string target, string text) => WriteAtomic(target, Utf8.GetBytes(text));

    private static void WriteAtomic(string target, byte[] bytes)
    {
        var temp = target + ".islet-tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, target, overwrite: true);
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(text)));

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private List<HookConnection> Load()
    {
        if (!File.Exists(stateFile))
        {
            return [];
        }

        var list = new List<HookConnection>();
        foreach (var o in (JsonNode.Parse(File.ReadAllText(stateFile, Utf8)) as JsonArray ?? []).OfType<JsonObject>())
        {
            list.Add(new HookConnection(
                o["agent"]?.GetValue<string>() ?? Agent,
                Enum.TryParse<HookScope>(o["scope"]?.GetValue<string>(), out var scope) ? scope : HookScope.Project,
                o["target"]!.GetValue<string>(),
                o["backup"]?.GetValue<string>(),
                o["createdFile"]?.GetValue<bool>() ?? false,
                o["writtenHash"]?.GetValue<string>() ?? string.Empty,
                DateTimeOffset.Parse(o["connectedAt"]?.GetValue<string>() ?? "2000-01-01T00:00:00Z", CultureInfo.InvariantCulture)));
        }

        return list;
    }

    private void Save(IEnumerable<HookConnection> connections)
    {
        var array = new JsonArray();
        foreach (var c in connections)
        {
            array.Add((JsonNode)new JsonObject
            {
                ["agent"] = c.Agent,
                ["scope"] = c.Scope.ToString(),
                ["target"] = c.TargetPath,
                ["backup"] = c.BackupPath,
                ["createdFile"] = c.CreatedFile,
                ["writtenHash"] = c.WrittenHash,
                ["connectedAt"] = c.ConnectedAt.ToString("O", CultureInfo.InvariantCulture),
            });
        }

        Directory.CreateDirectory(Path.GetDirectoryName(stateFile)!);
        WriteAtomic(stateFile, array.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }
}
