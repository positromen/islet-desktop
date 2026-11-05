using Islet.Core.Diagnostics;

namespace Islet.Core.Tests.Diagnostics;

public sealed class CrashPolicyTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void One_early_crash_does_not_request_safe_mode()
    {
        var policy = new CrashPolicy(_temp.Paths);

        policy.RecordCrash(TimeSpan.FromSeconds(5));

        policy.EarlyCrashCount.ShouldBe(1);
        policy.SafeModeRequested.ShouldBeFalse();
    }

    [Fact]
    public void Two_early_crashes_request_safe_mode()
    {
        var policy = new CrashPolicy(_temp.Paths);

        policy.RecordCrash(TimeSpan.FromSeconds(5));
        policy.RecordCrash(TimeSpan.FromSeconds(59));

        policy.SafeModeRequested.ShouldBeTrue();
    }

    [Fact]
    public void A_late_crash_resets_the_count()
    {
        var policy = new CrashPolicy(_temp.Paths);

        policy.RecordCrash(TimeSpan.FromSeconds(5));
        policy.RecordCrash(TimeSpan.FromMinutes(10));
        policy.RecordCrash(TimeSpan.FromSeconds(5));

        policy.SafeModeRequested.ShouldBeFalse();
    }

    [Fact]
    public void Healthy_run_clears_safe_mode()
    {
        var policy = new CrashPolicy(_temp.Paths);
        policy.RecordCrash(TimeSpan.Zero);
        policy.RecordCrash(TimeSpan.Zero);

        policy.MarkHealthy();

        policy.SafeModeRequested.ShouldBeFalse();
        policy.EarlyCrashCount.ShouldBe(0);
    }
}

public sealed class CrashReportTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private static CrashInfo Info(params string[] log) =>
        new("Dispatcher", new InvalidOperationException("Crash now"), "0.1.0", "Windows 10.0.26300", TimeSpan.FromSeconds(3), false, log);

    [Fact]
    public void Report_has_the_exception_and_the_log_lines()
    {
        var file = CrashReport.Write(_temp.Paths, Info("line one", "line two"), TimeProvider.System);

        var text = File.ReadAllText(file);
        text.ShouldContain("Crash now");
        text.ShouldContain("Source: Dispatcher");
        text.ShouldContain("Last 2 log lines");
        text.ShouldContain("line two");
    }

    [Fact]
    public void Old_reports_are_pruned()
    {
        Directory.CreateDirectory(_temp.Paths.Crash);
        for (var i = 0; i < CrashReport.KeepFiles + 5; i++)
        {
            File.WriteAllText(Path.Combine(_temp.Paths.Crash, $"crash-20200101-0000{i:00}-000.txt"), "old");
        }

        CrashReport.Write(_temp.Paths, Info(), TimeProvider.System);

        Directory.GetFiles(_temp.Paths.Crash, "crash-*.txt").Length.ShouldBe(CrashReport.KeepFiles);
    }
}

public class RedactorTests
{
    private readonly Redactor _redactor = new("siddh", @"C:\Users\siddh", "LAPTOP-42");

    [Fact]
    public void Profile_path_user_machine_and_email_are_removed()
    {
        var text = _redactor.Redact(@"Log at C:\USERS\siddh\AppData\Local\Islet on LAPTOP-42 for siddh, mail me@example.com");

        text.ShouldBe(@"Log at %USERPROFILE%\AppData\Local\Islet on <machine> for <user>, mail <email>");
    }

    [Fact]
    public void User_name_inside_another_word_is_kept()
    {
        _redactor.Redact("siddhartha").ShouldBe("siddhartha");
    }

    [Theory]
    [InlineData("Phone link on https://192.168.1.6:53111/", "Phone link on https://<ip>:53111/")]
    [InlineData("peer fe80::1c2b:3a4d:5e6f:7a8b%12", "peer <ip>%12")]
    [InlineData("Listening on 127.0.0.1:8080", "Listening on 127.0.0.1:8080")]
    [InlineData("Authorization: Bearer abcdEFGH12345678xyz", "Authorization: Bearer <token>")]
    [InlineData("calendar url ?key=s3cr3tValue&x=1", "calendar url ?key=<token>&x=1")]
    [InlineData("\"password\": \"hunter22\"", "\"password\": \"<token>\"")]
    [InlineData("used sk-ant-api03-AbCdEfGhIjKlMnOpQrSt", "used <token>")]
    [InlineData("jwt eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N", "jwt <token>")]
    [InlineData("id 3f2b8c1d9e7a6b5c4d3e2f1a0b9c8d7e6f5a4b3c", "id <token>")]
    public void IPs_and_tokens_are_removed(string text, string expected)
    {
        _redactor.Redact(text).ShouldBe(expected);
    }

    [Fact]
    public void Folders_outside_the_profile_keep_only_the_file_name()
    {
        _redactor.Redact(@"   at Islet.App.Timers.TimerService.Tick() in D:\@ SIDDHESH SAKLE PERSONAL\PROGRAMING\islet\src\Islet.App\Timers\TimerService.cs:line 129")
            .ShouldBe(@"   at Islet.App.Timers.TimerService.Tick() in <path>\TimerService.cs:line 129");
        _redactor.Redact(@"shelf added \\NAS-HOME\photos\Siddhesh\trip.png").ShouldBe(@"shelf added <path>\trip.png");
    }

    [Fact]
    public void Ordinary_log_lines_survive()
    {
        const string line = "2026-11-05 21:57:54.871 +05:30 [INF] Islet.App.Backups.BackupService Backup (daily) taken in 47 ms, 5163862 bytes";
        _redactor.Redact(line).ShouldBe(line);
    }
}

public class RingBufferTests
{
    [Fact]
    public void Keeps_the_newest_items_oldest_first()
    {
        var buffer = new RingBuffer<int>(3);
        foreach (var i in Enumerable.Range(1, 5))
        {
            buffer.Add(i);
        }

        buffer.Snapshot().ShouldBe([3, 4, 5]);
    }

    [Fact]
    public void Partially_filled_buffer_returns_what_it_has()
    {
        var buffer = new RingBuffer<int>(3);
        buffer.Add(1);

        buffer.Snapshot().ShouldBe([1]);
    }
}

public class StartupOptionsTests
{
    [Fact]
    public void Parses_switches_case_insensitively()
    {
        var options = StartupOptions.Parse(["--BACKGROUND", "--safe-mode", "--wait-for-pid", "1234", "--unknown"]);

        options.Background.ShouldBeTrue();
        options.SafeMode.ShouldBeTrue();
        options.WaitForPid.ShouldBe(1234);
        options.Quit.ShouldBeFalse();
    }

    [Fact]
    public void Wait_for_pid_without_a_number_is_ignored()
    {
        StartupOptions.Parse(["--wait-for-pid", "abc"]).WaitForPid.ShouldBeNull();
        StartupOptions.Parse(["--wipe-data", "4321"]).WipeDataAfterPid.ShouldBe(4321);
    }

    [Fact]
    public void Open_settings_can_name_the_agents_page()
    {
        var agents = StartupOptions.Parse(["--open-settings", "agents"]);
        var plain = StartupOptions.Parse(["--open-settings", "--background"]);

        agents.OpenSettings.ShouldBeTrue();
        agents.OpenAgentSettings.ShouldBeTrue();
        plain.OpenAgentSettings.ShouldBeFalse();
        plain.Background.ShouldBeTrue();
    }
}
