using Islet.Core.Music;

namespace Islet.Core.Tests.Music;

public class BandAnalyzerTests
{
    private const int Rate = 48000;

    private static float[] Sine(double hz, double seconds, double amplitude = 0.5) =>
        [.. Enumerable.Range(0, (int)(Rate * seconds)).Select(i => (float)(amplitude * Math.Sin(2 * Math.PI * hz * i / Rate)))];

    private static int Loudest(BandAnalyzer a) =>
        a.Levels.Select((v, i) => (v, i)).MaxBy(x => x.v).i;

    [Theory]
    [InlineData(90, 0)]
    [InlineData(300, 1)]
    [InlineData(1000, 2)]
    [InlineData(3500, 3)]
    [InlineData(9000, 4)]
    public void A_tone_lights_its_band(double hz, int band)
    {
        var analyzer = new BandAnalyzer(Rate);

        analyzer.Add(Sine(hz, 0.3), 0.01);

        Loudest(analyzer).ShouldBe(band);
        analyzer.Levels[band].ShouldBeGreaterThan(0.6f);
    }

    [Fact]
    public void Silence_stays_at_zero()
    {
        var analyzer = new BandAnalyzer(Rate);

        analyzer.Add(new float[Rate / 4], 0.01);

        analyzer.Levels.ShouldAllBe(v => v == 0);
    }

    [Fact]
    public void Louder_is_higher()
    {
        var quiet = new BandAnalyzer(Rate);
        var loud = new BandAnalyzer(Rate);

        quiet.Add(Sine(1000, 0.3, 0.02), 0.01);
        loud.Add(Sine(1000, 0.3, 0.5), 0.01);

        loud.Levels[2].ShouldBeGreaterThan(quiet.Levels[2]);
    }

    [Fact]
    public void Bars_fall_after_the_music_stops()
    {
        var analyzer = new BandAnalyzer(Rate);
        analyzer.Add(Sine(1000, 0.3), 0.01);
        var before = analyzer.Levels[2];

        analyzer.Decay(0.2);
        var mid = analyzer.Levels[2];
        analyzer.Decay(1);

        mid.ShouldBeLessThan(before);
        analyzer.Levels[2].ShouldBe(0);
    }

    [Fact]
    public void Analyses_with_overlap()
    {
        var analyzer = new BandAnalyzer(Rate);

        analyzer.Add(new float[BandAnalyzer.Size - 1], 0.01).ShouldBeFalse();
        analyzer.Add(new float[1], 0.01).ShouldBeTrue();
        analyzer.Add(new float[BandAnalyzer.Size / 2], 0.01).ShouldBeTrue();
    }
}
