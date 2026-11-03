using Islet.Core.Controls;
using Islet.Platform.Audio;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Platform.Tests.Audio;

/// <summary>
/// The real speakers: a 1% nudge must come back through the change callback, then the owner's
/// exact level is restored.
/// </summary>
[Collection("Speakers")]
public class AudioEndpointsTests
{
    [Fact]
    public async Task Volume_changes_come_back_through_the_callback()
    {
        using var endpoints = new AudioEndpoints(NullLogger<AudioEndpoints>.Instance);
        endpoints.Start();
        if (endpoints.State.Volume is not { } before)
        {
            Assert.Skip("No audio output device.");
            return;
        }

        var seen = new TaskCompletionSource<EndpointState>(TaskCreationOptions.RunContinuationsAsynchronously);
        endpoints.Changed += (_, state) =>
        {
            if (state.Volume is { } v && Math.Abs(v - before) > 0.005f)
            {
                seen.TrySetResult(state);
            }
        };

        var target = before > 0.5f ? before - 0.01f : before + 0.01f;
        try
        {
            endpoints.SetVolume(target);
            var state = await seen.Task.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
            state.Volume.ShouldNotBeNull().ShouldBe(target, tolerance: 0.002f);
        }
        finally
        {
            endpoints.SetVolume(before);
        }

        endpoints.State.OutputName.ShouldNotBeNullOrWhiteSpace();
    }
}
