using Islet.Core.Agents.Usage;

namespace Islet.Core.Tests.Agents;

public sealed class PricingTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 11, 5, 6, 0, 0, TimeSpan.Zero);
    private readonly string _folder = Directory.CreateTempSubdirectory("islet-pricing-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Opus_5_5_costs_what_its_stated_prices_say()
    {
        var table = PriceTable.Embedded;
        table.AsOf.ShouldBe("2026-10-06");
        var opus = table.For("claude-opus-5-5")!;
        (opus.Input, opus.Output, opus.Write5m, opus.Write1h, opus.Read).ShouldBe((4m, 20m, 5m, 8m, 0.2m));
        opus.Derived.ShouldBeEmpty();

        // 1M of each kind: 4 + 20 + 5 + 8 + 0.20 = 37.20 USD.
        var reply = new UsageReply("k", At, "claude-opus-5-5", "p", 1_000_000, 1_000_000, 1_000_000, 1_000_000, 1_000_000);
        table.Cost(reply).ShouldBe(37.2m);

        // A typical agent turn: 10×4 + 200×20 + 1,000×5 + 2,000×8 + 50,000×0.20 = 35,040 per million.
        table.Cost(new UsageReply("k", At, "claude-opus-5-5", "p", 10, 200, 1000, 2000, 50000)).ShouldBe(0.03504m);
    }

    [Fact]
    public void Dated_ids_use_their_base_model_and_unknown_models_have_no_cost()
    {
        var table = PriceTable.Embedded;
        table.For("claude-haiku-4-5-20251001")!.Model.ShouldBe("claude-haiku-4-5");
        table.For("claude-opus-5")!.Model.ShouldBe("claude-opus-5");
        table.For("claude-opus-5-5")!.Model.ShouldBe("claude-opus-5-5");
        table.For("claude-opus-5-5[1m]")!.Model.ShouldBe("claude-opus-5-5");
        table.For("gpt-5").ShouldBeNull();
        table.Cost(new UsageReply("k", At, "some-other-model", "p", 1000, 1000, 0, 0, 0)).ShouldBeNull();
    }

    [Fact]
    public void Every_embedded_price_is_sane_and_derived_fields_follow_the_standard_multipliers()
    {
        foreach (var m in PriceTable.Embedded.Models)
        {
            m.Input.ShouldBeGreaterThan(0);
            m.Output.ShouldBeGreaterThan(m.Input);
            m.Read.ShouldBeLessThan(m.Input);
            if (m.Derived!.Contains("write5m"))
            {
                m.Write5m.ShouldBe(m.Input * 1.25m);
            }

            if (m.Derived.Contains("write1h"))
            {
                m.Write1h.ShouldBe(m.Input * 2m);
            }

            if (m.Derived.Contains("read"))
            {
                m.Read.ShouldBe(m.Input * 0.1m);
            }
        }
    }

    [Fact]
    public void An_override_file_replaces_only_its_models_and_a_broken_one_is_ignored()
    {
        var file = Path.Combine(_folder, "pricing.json");
        File.WriteAllText(file, """{ "asOf": "2026-12-01", "models": [ { "model": "claude-opus-5-5", "input": 3, "output": 15, "write5m": 3.75, "write1h": 6, "read": 0.15 } ] }""");
        var table = PriceTable.Load(file);
        table.AsOf.ShouldBe("2026-12-01");
        table.For("claude-opus-5-5")!.Input.ShouldBe(3m);
        table.For("claude-sonnet-5-5")!.Input.ShouldBe(2m);

        File.WriteAllText(file, "{ not json");
        PriceTable.Load(file).ShouldBeSameAs(PriceTable.Embedded);
        PriceTable.Load(Path.Combine(_folder, "missing.json")).ShouldBeSameAs(PriceTable.Embedded);
    }
}
