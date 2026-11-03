using Islet.Core.Settings;
using Islet.Core.Startup;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Islet.Core.Tests.Startup;

public sealed class StartWithWindowsTests : IDisposable
{
    private const string Exe = @"C:\Apps\Islet\Islet.exe";
    private static readonly string Command = StartWithWindows.CommandFor(Exe);

    private readonly TempDirectory _temp = new();
    private readonly IStartupRegistration _registration = Substitute.For<IStartupRegistration>();
    private readonly SettingsService _settings;
    private readonly StartWithWindows _sut;

    public StartWithWindowsTests()
    {
        _settings = new SettingsService(_temp.Paths, NullLogger<SettingsService>.Instance);
        _settings.Load();
        _sut = new StartWithWindows(_registration, _settings, NullLogger<StartWithWindows>.Instance);
    }

    public void Dispose()
    {
        _sut.Dispose();
        _temp.Dispose();
    }

    private void SetEnabled(bool on) =>
        _settings.Update(s => s with { General = s.General with { StartWithWindows = on } });

    [Fact]
    public void Command_quotes_the_path_and_starts_in_background()
    {
        Command.ShouldBe("\"C:\\Apps\\Islet\\Islet.exe\" --background");
    }

    [Fact]
    public void Turning_on_writes_the_entry()
    {
        _sut.Start(Exe);

        SetEnabled(true);

        _registration.Received(1).Write(Command);
    }

    [Fact]
    public void Turning_off_removes_the_entry()
    {
        _registration.ReadCommand().Returns(Command);
        SetEnabled(true);
        _sut.Start(Exe);

        SetEnabled(false);

        _registration.Received(1).Remove();
    }

    [Fact]
    public void Start_repairs_an_entry_that_points_to_an_old_location()
    {
        _registration.ReadCommand().Returns("\"D:\\old\\Islet.exe\" --background");
        SetEnabled(true);

        _sut.Start(Exe);

        _registration.Received(1).Write(Command);
    }

    [Fact]
    public void Start_leaves_a_correct_entry_alone()
    {
        _registration.ReadCommand().Returns(Command);
        SetEnabled(true);

        _sut.Start(Exe);

        _registration.DidNotReceive().Write(Arg.Any<string>());
    }

    [Fact]
    public void Start_removes_a_leftover_entry_when_the_setting_is_off()
    {
        _registration.ReadCommand().Returns(Command);

        _sut.Start(Exe);

        _registration.Received(1).Remove();
    }
}
