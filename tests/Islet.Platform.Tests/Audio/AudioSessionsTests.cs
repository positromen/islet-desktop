using Islet.Platform.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Islet.Platform.Tests.Audio;

/// <summary>
/// CTL-17 on the real speakers: this test process plays silence, finds its own session, changes
/// only that app's volume, and leaves the master level alone.
/// </summary>
[Collection("Speakers")]
public class AudioSessionsTests
{
    [Fact]
    public async Task Changing_one_app_leaves_the_master_alone()
    {
        if (Volume.Master is not { } master)
        {
            Assert.Skip("No audio output device.");
            return;
        }

#pragma warning disable CS0618 // the simple shared-mode player is all a test needs
        using var output = new WasapiOut(AudioClientShareMode.Shared, 50);
#pragma warning restore CS0618
        output.Init(new SilenceProvider(WaveFormat.CreateIeeeFloatWaveFormat(48000, 2)));
        output.Play();
        var pid = Environment.ProcessId;
        Islet.Core.Controls.AudioSessionInfo? mine = null;
        for (var i = 0; i < 20 && mine is null; i++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            mine = AudioSessions.Snapshot().FirstOrDefault(s => s.ProcessId == pid);
        }

        mine.ShouldNotBeNull();
        AudioSessions.SetVolume([pid], 0.3f);
        AudioSessions.Snapshot().First(s => s.ProcessId == pid).Volume.ShouldBe(0.3f, tolerance: 0.01f);
        AudioSessions.SetMuted([pid], true);
        AudioSessions.Snapshot().First(s => s.ProcessId == pid).Muted.ShouldBeTrue();
        Volume.Master.ShouldNotBeNull().ShouldBe(master, tolerance: 0.001f);
        output.Stop();
    }
}
