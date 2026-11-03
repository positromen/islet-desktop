using Islet.Core.Controls;

namespace Islet.Core.Tests.Controls;

public sealed class VolumeKeysTests
{
    [Theory]
    [InlineData(0xAF, VolumeKey.Up)]
    [InlineData(0xAE, VolumeKey.Down)]
    [InlineData(0xAD, VolumeKey.Mute)]
    public void The_three_volume_keys_are_recognised(int vk, VolumeKey key) => VolumeKeys.For(vk).ShouldBe(key);

    [Theory]
    [InlineData(0x41)] // A
    [InlineData(0xB3)] // media play/pause
    [InlineData(0x0D)] // Enter
    public void Every_other_key_passes_through(int vk) => VolumeKeys.For(vk).ShouldBeNull();

    [Fact]
    public void Steps_follow_the_setting()
    {
        VolumeKeys.Step(VolumeKey.Up, 2).ShouldBe(0.02f, 0.0001f);
        VolumeKeys.Step(VolumeKey.Down, 5).ShouldBe(-0.05f, 0.0001f);
        VolumeKeys.Step(VolumeKey.Mute, 5).ShouldBe(0);
    }
}
