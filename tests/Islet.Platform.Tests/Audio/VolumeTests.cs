using Islet.Platform.Audio;

namespace Islet.Platform.Tests.Audio;

/// <summary>Reads the real speakers' volume; changes it by zero so the owner's level is untouched.</summary>
[Collection("Speakers")]
public class VolumeTests
{
    [Fact]
    public void Master_volume_reads_back()
    {
        if (Volume.Master is not { } before)
        {
            Assert.Skip("No audio output device.");
            return;
        }

        Volume.ChangeMaster(0).ShouldNotBeNull().ShouldBe(before, tolerance: 0.001f);
        Volume.Master.ShouldNotBeNull().ShouldBe(before, tolerance: 0.001f);
    }

    [Fact]
    public void An_app_without_audio_sessions_has_no_volume()
    {
        Volume.ChangeApp("no-such-app.exe", 0).ShouldBeNull();
    }
}
