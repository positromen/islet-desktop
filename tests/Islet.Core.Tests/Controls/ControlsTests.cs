using Islet.Core.Controls;

namespace Islet.Core.Tests.Controls;

public sealed class ControlsTests
{
    [Theory]
    [InlineData(AudioFormFactor.Headphones, "Speakers (Realtek)", true)]
    [InlineData(AudioFormFactor.Headset, "Jabra", true)]
    [InlineData(AudioFormFactor.Speakers, "Galaxy Buds2 Pro", true)]
    [InlineData(AudioFormFactor.Unknown, "WH-1000XM4 Headphones", true)]
    [InlineData(AudioFormFactor.Speakers, "Speakers (Realtek)", false)]
    [InlineData(AudioFormFactor.DigitalAudioDisplay, "LG HDR 4K", false)]
    public void Headphones_are_told_from_speakers_and_displays(AudioFormFactor form, string name, bool expected) =>
        AudioDevices.LooksLikeHeadphones(form, name).ShouldBe(expected);

    [Fact]
    public void One_wheel_notch_is_the_step_percent()
    {
        AudioDevices.WheelStep(120, 2).ShouldBe(0.02f, 0.0001f);
        AudioDevices.WheelStep(-240, 5).ShouldBe(-0.10f, 0.0001f);
    }

    [Fact]
    public void Settings_clamp_the_step_and_sort_battery_levels()
    {
        var controls = new ControlsSettings { WheelStepPercent = 50, LowBatteryLevels = [5, 20, 0, 10, 20, 150] }.Normalized();
        controls.WheelStepPercent.ShouldBe(10);
        controls.LowBatteryLevels.ShouldBe([20, 10, 5]);
        controls.ReplaceVolumeFlyout.ShouldBeFalse();
    }
}

public sealed class VolumeOsdTests
{
    private static EndpointState S(float? volume = 0.4f, bool muted = false, bool? mic = false, string name = "Speakers") =>
        new(name, volume, muted, "Mic", mic, AudioFormFactor.Speakers);

    [Fact]
    public void Volume_changes_from_anywhere_show_the_level()
    {
        VolumeOsd.For(S(0.40f), S(0.36f))!.Title.ShouldBe("Volume 36%");
        VolumeOsd.For(S(0.40f), S(0.402f)).ShouldBeNull();
        VolumeOsd.For(null, S()).ShouldBeNull();
    }

    [Fact]
    public void Mute_and_unmute_show()
    {
        VolumeOsd.For(S(muted: false), S(muted: true))!.Title.ShouldBe("Muted");
        VolumeOsd.For(S(muted: true), S(muted: false))!.Title.ShouldBe("Volume 40%");
    }

    [Fact]
    public void Microphone_mute_shows_on_its_own_id()
    {
        var osd = VolumeOsd.For(S(mic: false), S(mic: true))!;
        (osd.Id, osd.Title).ShouldBe((VolumeOsd.MicId, "Microphone off"));
    }

    [Fact]
    public void Switching_output_device_shows_nothing_here()
    {
        VolumeOsd.For(S(0.4f, name: "Speakers"), S(0.8f, name: "Headphones")).ShouldBeNull();
    }
}
