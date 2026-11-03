using System.Text.Json.Nodes;
using Islet.Core.Agents.Hooks;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Agents;

public sealed class HookConfigTests : IDisposable
{
    private const string Exe = @"C:\Users\me\AppData\Local\Islet\bin\isletctl.exe";

    private const string OwnerSettings = """
        {
          // the owner's own comment
          "model": "opus",
          "permissions": { "allow": ["Bash(npm test)"] },
          "hooks": {
            "PreToolUse": [
              { "matcher": "Bash", "hooks": [ { "type": "command", "command": "C:\\tools\\audit.exe" } ] }
            ]
          }
        }
        """;

    private readonly string _dir = Directory.CreateTempSubdirectory("islet-hooks-").FullName;
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 3, 18, 0, 0, TimeSpan.Zero));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private HookConnector Connector() => new(Path.Combine(_dir, "state", "agent-connections.json"), Exe, _time);

    [Fact]
    public void Connect_adds_sync_decision_hooks_and_async_event_hooks()
    {
        var hooks = JsonNode.Parse(HookConfig.Connect(null, Exe))!["hooks"]!;

        var permission = hooks["PermissionRequest"]![0]!["hooks"]![0]!;
        permission["command"]!.GetValue<string>().ShouldBe(Exe);
        permission["args"]!.AsArray().Select(a => a!.GetValue<string>()).ShouldBe(["hook", "claude"]);
        permission["async"].ShouldBeNull();
        permission["timeout"]!.GetValue<int>().ShouldBe(60);

        var pre = hooks["PreToolUse"]!.AsArray();
        pre[0]!["matcher"]!.GetValue<string>().ShouldBe("AskUserQuestion|ExitPlanMode");
        pre[1]!["hooks"]![0]!["async"]!.GetValue<bool>().ShouldBeTrue();
        pre[1]!["hooks"]![0]!["args"]!.AsArray().Select(a => a!.GetValue<string>()).ShouldContain("--async");

        foreach (var name in HookConfig.AsyncEvents)
        {
            hooks[name].ShouldNotBeNull(name);
        }
    }

    [Fact]
    public void Connect_keeps_the_owners_settings_and_hooks()
    {
        var root = JsonNode.Parse(HookConfig.Connect(OwnerSettings, Exe))!;

        root["model"]!.GetValue<string>().ShouldBe("opus");
        root["permissions"]!["allow"]![0]!.GetValue<string>().ShouldBe("Bash(npm test)");
        root["hooks"]!["PreToolUse"]![0]!["hooks"]![0]!["command"]!.GetValue<string>().ShouldBe(@"C:\tools\audit.exe");
        HookConfig.IsConnected(root.ToJsonString()).ShouldBeTrue();
    }

    [Fact]
    public void Connect_twice_does_not_duplicate()
    {
        var twice = HookConfig.Connect(HookConfig.Connect(OwnerSettings, Exe), Exe);

        JsonNode.Parse(twice)!["hooks"]!["PermissionRequest"]!.AsArray().Count.ShouldBe(1);
        JsonNode.Parse(twice)!["hooks"]!["PreToolUse"]!.AsArray().Count.ShouldBe(3); // owner's + sync + async
    }

    [Fact]
    public void Disconnect_removes_only_islet_entries()
    {
        var root = JsonNode.Parse(HookConfig.Disconnect(HookConfig.Connect(OwnerSettings, Exe)))!;

        HookConfig.IsConnected(root.ToJsonString()).ShouldBeFalse();
        root["hooks"]!.AsObject().Select(p => p.Key).ShouldBe(["PreToolUse"]);
        root["hooks"]!["PreToolUse"]![0]!["hooks"]![0]!["command"]!.GetValue<string>().ShouldBe(@"C:\tools\audit.exe");
    }

    [Fact]
    public void Preview_shows_what_will_be_added()
    {
        var target = HookConnector.ProjectSettingsPath(_dir);

        var preview = Connector().Preview(target);

        preview.Before.ShouldBeNull();
        preview.Diff.ShouldAllBe(l => l.Kind == DiffKind.Added);
        File.Exists(target).ShouldBeFalse("a preview never writes");
    }

    [Fact]
    public void Disconnect_restores_the_original_file_byte_for_byte()
    {
        var target = HookConnector.UserSettingsPath(_dir);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var original = System.Text.Encoding.UTF8.GetBytes(OwnerSettings.Replace("\n", "\r\n", StringComparison.Ordinal));
        File.WriteAllBytes(target, original);
        var connector = Connector();

        var connection = connector.Connect(connector.Preview(target), HookScope.User);
        File.Exists(connection.BackupPath).ShouldBeTrue();
        HookConfig.IsConnected(File.ReadAllText(target)).ShouldBeTrue();

        connector.Disconnect(connection).ShouldBe(DisconnectResult.Restored);
        File.ReadAllBytes(target).ShouldBe(original);
        File.Exists(connection.BackupPath).ShouldBeFalse();
        connector.Connections.ShouldBeEmpty();
    }

    [Fact]
    public void Disconnect_deletes_a_file_islet_created()
    {
        var target = HookConnector.ProjectSettingsPath(_dir);
        var connector = Connector();

        var connection = connector.Connect(connector.Preview(target), HookScope.Project);
        connector.Disconnect(connection).ShouldBe(DisconnectResult.Restored);

        File.Exists(target).ShouldBeFalse();
    }

    [Fact]
    public void Disconnect_after_owner_edits_removes_only_islet_entries()
    {
        var target = HookConnector.UserSettingsPath(_dir);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, OwnerSettings);
        var connector = Connector();
        var connection = connector.Connect(connector.Preview(target), HookScope.User);
        var edited = JsonNode.Parse(File.ReadAllText(target))!;
        edited["theme"] = "dark";
        File.WriteAllText(target, edited.ToJsonString());

        connector.Disconnect(connection).ShouldBe(DisconnectResult.Removed);

        var root = JsonNode.Parse(File.ReadAllText(target))!;
        root["theme"]!.GetValue<string>().ShouldBe("dark");
        HookConfig.IsConnected(root.ToJsonString()).ShouldBeFalse();
        File.Exists(connection.BackupPath).ShouldBeTrue("the original is kept when it can't be restored as is");
    }

    [Fact]
    public void Connect_refuses_when_the_file_changed_after_the_preview()
    {
        var target = HookConnector.ProjectSettingsPath(_dir);
        var connector = Connector();
        var preview = connector.Preview(target);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, "{}");

        Should.Throw<InvalidOperationException>(() => connector.Connect(preview, HookScope.Project));
        File.ReadAllText(target).ShouldBe("{}");
    }

    [Fact]
    public void Disconnect_all_clears_every_connection()
    {
        var connector = Connector();
        connector.Connect(connector.Preview(HookConnector.ProjectSettingsPath(Path.Combine(_dir, "a"))), HookScope.Project);
        connector.Connect(connector.Preview(HookConnector.ProjectSettingsPath(Path.Combine(_dir, "b"))), HookScope.Project);

        connector.DisconnectAll().ShouldBe(2);

        connector.Connections.ShouldBeEmpty();
        File.Exists(HookConnector.ProjectSettingsPath(Path.Combine(_dir, "a"))).ShouldBeFalse();
    }

    [Fact]
    public void Diff_marks_added_and_removed_lines()
    {
        var diff = LineDiff.Compute("a\nb\nc", "a\nx\nc");

        diff.Select(l => l.ToString()).ShouldBe(["  a", "- b", "+ x", "  c"]);
    }
}
