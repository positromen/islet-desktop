using Islet.Core.Controls;

namespace Islet.Core.Tests.Controls;

public sealed class BrightnessTests
{
    [Theory]
    [InlineData(50u, 0u, 100u, 50)]
    [InlineData(128u, 0u, 255u, 50)]
    [InlineData(300u, 0u, 255u, 100)]
    [InlineData(5u, 10u, 10u, 0)]
    public void Ddc_ranges_map_to_percent(uint value, uint min, uint max, int expected) =>
        BrightnessScale.ToPercent(value, min, max).ShouldBe(expected);

    [Fact]
    public void Percent_maps_back_into_the_monitor_range()
    {
        BrightnessScale.FromPercent(50, 0, 255).ShouldBe(128u);
        BrightnessScale.FromPercent(150, 0, 100).ShouldBe(100u);
        BrightnessScale.FromPercent(-5, 20, 80).ShouldBe(20u);
    }
}
