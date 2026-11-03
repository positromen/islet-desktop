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
