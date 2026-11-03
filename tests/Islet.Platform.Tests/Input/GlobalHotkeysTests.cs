using Islet.Core.Input;
using Islet.Platform.Input;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Platform.Tests.Input;

[Collection("HookThread")]
public sealed class GlobalHotkeysTests : IDisposable
{
    // An unlikely chord so the test doesn't fight the owner's real shortcuts.
    private static readonly KeyChord TestChord = KeyChord.Parse("Ctrl+Alt+Shift+F23");

    private readonly HookThread _thread = new(NullLogger<HookThread>.Instance);
    private readonly GlobalHotkeys _first;
    private readonly GlobalHotkeys _second;

    public GlobalHotkeysTests()
    {
        _first = new GlobalHotkeys(_thread, NullLogger<GlobalHotkeys>.Instance);
        _second = new GlobalHotkeys(_thread, NullLogger<GlobalHotkeys>.Instance);
    }

    public void Dispose()
    {
        _first.Dispose();
        _second.Dispose();
        _thread.Dispose();
    }

    [Fact]
    public async Task Registers_a_free_shortcut()
    {
        var result = await _first.RegisterAsync("test", TestChord, () => { });

        result.Registered.ShouldBeTrue();
        result.Problem.ShouldBeNull();
    }

    [Fact]
    public async Task A_taken_shortcut_reports_a_conflict_instead_of_throwing()
    {
        await _first.RegisterAsync("first", TestChord, () => { });

        var result = await _second.RegisterAsync("second", TestChord, () => { });

        result.Registered.ShouldBeFalse();
        result.Problem.ShouldNotBeNull().ShouldContain("is taken by another app");
        result.Problem.ShouldContain("AltGr");
    }

    [Fact]
    public async Task Work_runs_on_the_hook_thread()
    {
        var name = await _thread.InvokeAsync(() => Thread.CurrentThread.Name);

        name.ShouldBe("Islet hook thread");
    }
}
