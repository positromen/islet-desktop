using Islet.Core.Island;
using Islet.Core.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.Island;

public class IslandLayoutTests
{
    [Theory]
    [InlineData(IslandStyle.Notch, 184, 30, 0, 8)]
    [InlineData(IslandStyle.Capsule, 204, 34, 6, 0)]
    [InlineData(IslandStyle.Minimal, 56, 5, 4, 0)]
    public void Collapsed_sizes_match_the_spec(IslandStyle style, double along, double across, double gap, double ear)
    {
        var shape = IslandLayout.For(style, IslandState.Collapsed, IslandEdge.Top);

        (shape.Along, shape.Across, shape.Gap, shape.EarRadius).ShouldBe((along, across, gap, ear));
    }

    [Fact]
    public void Expanded_is_clamped_to_the_spec_limits()
    {
        var tooBig = IslandLayout.For(IslandStyle.Capsule, IslandState.Expanded, IslandEdge.Top, 9000, 9000);
        var tooSmall = IslandLayout.For(IslandStyle.Capsule, IslandState.Expanded, IslandEdge.Top, 1, 1);

        (tooBig.Along, tooBig.Across).ShouldBe((640, 340));
        (tooSmall.Along, tooSmall.Across).ShouldBe((360, 160));
        tooBig.CornerRadius.ShouldBe(26);
    }

    [Fact]
    public void Notch_stays_flush_with_the_edge_when_expanded()
    {
        var shape = IslandLayout.For(IslandStyle.Notch, IslandState.Expanded, IslandEdge.Top);

        shape.Gap.ShouldBe(0);
        shape.EarRadius.ShouldBe(IslandLayout.NotchEar);
    }

    [Fact]
    public void Peek_is_bigger_than_collapsed()
    {
        foreach (var style in Enum.GetValues<IslandStyle>())
        {
            var collapsed = IslandLayout.For(style, IslandState.Collapsed, IslandEdge.Top);
            var peek = IslandLayout.For(style, IslandState.Peek, IslandEdge.Top);
            peek.Along.ShouldBeGreaterThan(collapsed.Along);
            peek.Across.ShouldBeGreaterThan(collapsed.Across);
        }
    }

    [Fact]
    public void Hidden_only_fades()
    {
        var hidden = IslandLayout.For(IslandStyle.Notch, IslandState.Hidden, IslandEdge.Top);

        hidden.Opacity.ShouldBe(0);
        hidden.Along.ShouldBe(184);
    }

    [Fact]
    public void Side_dock_is_a_vertical_pill_and_opens_into_a_card()
    {
        var collapsed = IslandLayout.For(IslandStyle.Capsule, IslandState.Collapsed, IslandEdge.Right);
        var expanded = IslandLayout.For(IslandStyle.Capsule, IslandState.Expanded, IslandEdge.Right, expandedHeight: 220);

        collapsed.Along.ShouldBeGreaterThan(collapsed.Across);
        (expanded.Along, expanded.Across).ShouldBe((220, IslandLayout.SideExpandedWidth));
    }

    [Fact]
    public void Window_fits_the_biggest_shape()
    {
        var (along, across) = IslandLayout.WindowSize(IslandEdge.Top);

        along.ShouldBeGreaterThanOrEqualTo(IslandLayout.MaxExpandedWidth);
        across.ShouldBeGreaterThanOrEqualTo(IslandLayout.MaxExpandedHeight + IslandLayout.CapsuleGap);
    }
}

public sealed class IslandSettingsTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Island_settings_round_trip_including_positions()
    {
        var first = new SettingsService(_temp.Paths, NullLogger<SettingsService>.Instance);
        first.Load();
        first.Update(s => s with
        {
            Island = s.Island with
            {
                Style = IslandStyle.Capsule,
                Opacity = 70,
                DisabledModules = ["calendar"],
                Positions = new Dictionary<string, IslandPosition> { [@"\\.\DISPLAY1"] = new(0.3, 500) },
            },
        });

        var second = new SettingsService(_temp.Paths, NullLogger<SettingsService>.Instance);
        second.Load();

        second.Current.Island.ShouldBe(first.Current.Island);
        second.Current.Island.Positions[@"\\.\DISPLAY1"].ExpandedWidth.ShouldBe(500);
    }

    [Fact]
    public void Out_of_range_values_are_clamped()
    {
        var island = new IslandSettings { Opacity = 5, HoverDelayMs = 5000, AutoCollapseSeconds = 0 }.Normalized();

        (island.Opacity, island.HoverDelayMs, island.AutoCollapseSeconds).ShouldBe((30, 1000, 1));
    }

    [Fact]
    public void A_file_without_the_island_section_gets_defaults()
    {
        File.WriteAllText(_temp.Paths.SettingsFile, """{ "schemaVersion": 1, "general": { "startWithWindows": false } }""");
        var service = new SettingsService(_temp.Paths, NullLogger<SettingsService>.Instance);

        service.Load();

        service.Current.Island.ShouldBe(new IslandSettings());
        service.LoadWarning.ShouldBeNull();
    }

    [Fact]
    public void A_partial_island_section_keeps_the_other_defaults()
    {
        // Regression: missing keys used to load as 0 (opacity 0 → clamped to 30%).
        File.WriteAllText(_temp.Paths.SettingsFile, """{ "schemaVersion": 1, "island": { "style": "Capsule" } }""");
        var service = new SettingsService(_temp.Paths, NullLogger<SettingsService>.Instance);

        service.Load();

        var island = service.Current.Island;
        island.Style.ShouldBe(IslandStyle.Capsule);
        (island.Opacity, island.HoverDelayMs, island.AutoCollapseSeconds, island.Visible).ShouldBe((100, 150, 3, true));
    }

    [Fact]
    public void Equal_contents_count_as_no_change()
    {
        var a = new IslandSettings { DisabledModules = ["x"] };
        var b = new IslandSettings { DisabledModules = ["x"] };

        a.ShouldBe(b);
    }
}
