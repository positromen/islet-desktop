using Islet.Platform.Input;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Platform.Tests.Input;

/// <summary>
/// CTL-14: the opt-in keyboard hook installs and removes cleanly. No keys are sent; the hook only
/// takes the three volume keys, so typing during the test is unaffected.
/// </summary>
[Collection("HookThread")]
public sealed class VolumeKeyHookTests : IDisposable
{
    private readonly HookThread _thread = new(NullLogger<HookThread>.Instance);

    public void Dispose() => _thread.Dispose();

    [Fact]
    public async Task Installs_and_removes()
    {
        using var hook = new VolumeKeyHook(_thread, NullLogger<VolumeKeyHook>.Instance);
        (await hook.StartAsync(_ => { })).ShouldBeTrue();
        hook.IsInstalled.ShouldBeTrue();
        (await hook.StartAsync(_ => { })).ShouldBeTrue(); // a second start is a no-op
        await hook.StopAsync();
        hook.IsInstalled.ShouldBeFalse();
    }
}
