using System.IO.Compression;
using Islet.Core.Agents.Hooks;
using Islet.Core.Diagnostics;
using Islet.Core.Secrets;
using Islet.Core.Startup;
using Islet.Core.Storage;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Islet.Core.Tests.Storage;

public sealed class DataWipeTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Outside_data_hooks_secrets_and_the_startup_entry_all_go()
    {
        var owner = Path.Combine(_temp.Path, "claude-settings.json");
        File.WriteAllText(owner, """{ "model": "opus" }""");
        var hooks = new HookConnector(Path.Combine(_temp.Path, "connections.json"), @"C:\Islet\bin\islet-hook.exe", new FakeTimeProvider());
        hooks.Connect(hooks.Preview(owner), HookScope.User);
        var secrets = Substitute.For<ISecretStore>();
        secrets.DeleteAll().Returns(2);
        var startup = Substitute.For<IStartupRegistration>();
        startup.ReadCommand().Returns(@"""C:\Islet\Islet.exe"" --background");

        var steps = DataWipe.RemoveOutsideData(hooks, secrets, startup);

        steps.ShouldBe(new WipeSteps(HooksRemoved: 1, SecretsRemoved: 2, StartupEntryRemoved: true));
        File.ReadAllText(owner).ShouldBe("""{ "model": "opus" }""");
        startup.Received(1).Remove();
    }

    [Fact]
    public void The_data_folder_is_deleted_but_a_folder_that_isnt_Islets_is_refused()
    {
        var data = Path.Combine(_temp.Path, "Islet");
        Directory.CreateDirectory(Path.Combine(data, "logs"));
        File.WriteAllText(Path.Combine(data, "logs", "islet.log"), "x");
        var owner = Path.Combine(_temp.Path, "Documents");
        Directory.CreateDirectory(owner);
        File.WriteAllText(Path.Combine(owner, "mine.txt"), "keep");

        DataWipe.DeleteDataFolder(new IsletPaths(data)).ShouldBe(0);
        Directory.Exists(data).ShouldBeFalse();

        Should.Throw<InvalidOperationException>(() => DataWipe.DeleteDataFolder(new IsletPaths(owner)));
        File.ReadAllText(Path.Combine(owner, "mine.txt")).ShouldBe("keep");
    }

    [Fact]
    public void The_error_report_holds_redacted_logs_and_crash_reports()
    {
        var paths = _temp.Paths;
        Directory.CreateDirectory(paths.Logs);
        Directory.CreateDirectory(paths.Crash);
        File.WriteAllText(Path.Combine(paths.Logs, "islet20261105.log"), @"[ERR] at C:\Users\siddh\x.cs from 192.168.1.6 token=abcd1234efgh");
        File.WriteAllText(Path.Combine(paths.Crash, "crash-1.txt"), "siddh crashed");
        var redactor = new Redactor("siddh", @"C:\Users\siddh", "LAPTOP-42");

        var file = ReportBundle.Export(paths, redactor, "Summary for siddh", Path.Combine(_temp.Path, "out"), new DateTimeOffset(2026, 11, 5, 10, 0, 0, TimeSpan.Zero));

        Path.GetFileName(file).ShouldBe("islet-report-20261105-100000.zip");
        using var zip = ZipFile.OpenRead(file);
        zip.Entries.Select(e => e.FullName).Order().ShouldBe(["crash/crash-1.txt", "logs/islet20261105.log", "summary.txt"]);
        var all = string.Join("\n", zip.Entries.Select(e => new StreamReader(e.Open()).ReadToEnd()));
        all.ShouldNotContain("siddh");
        all.ShouldNotContain("192.168");
        all.ShouldNotContain("abcd1234efgh");
        all.ShouldContain(@"%USERPROFILE%\x.cs");
    }
}
