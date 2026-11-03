using Islet.Core.Capabilities;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Islet.Core.Tests.Capabilities;

public class CapabilityRegistryTests
{
    private readonly CapabilityRegistry _registry = new(NullLogger<CapabilityRegistry>.Instance);

    [Fact]
    public void Unknown_capability_is_not_available()
    {
        _registry.IsAvailable("nope").ShouldBeFalse();
        _registry.Get("nope").ShouldBeNull();
    }

    [Fact]
    public void Set_stores_and_raises_changed_once_per_real_change()
    {
        var raised = 0;
        _registry.Changed += (_, _) => raised++;
        var capability = new Capability("os", "Windows version", CapabilityState.Available);

        _registry.Set(capability);
        _registry.Set(capability with { });

        raised.ShouldBe(1);
        _registry.IsAvailable("os").ShouldBeTrue();
    }

    [Fact]
    public void Partial_counts_as_available()
    {
        _registry.Set(new Capability("x", "X", CapabilityState.Partial, "Only on the main monitor"));

        _registry.IsAvailable("x").ShouldBeTrue();
    }

    [Fact]
    public void All_is_sorted_by_name()
    {
        _registry.Set(new Capability("b", "Bravo", CapabilityState.Available));
        _registry.Set(new Capability("a", "Alpha", CapabilityState.Unavailable, "Missing"));

        _registry.All.Select(c => c.Name).ShouldBe(["Alpha", "Bravo"]);
    }

    [Fact]
    public async Task ProbeAll_records_results_and_turns_failures_into_reasons()
    {
        var good = Substitute.For<ICapabilityProbe>();
        good.Id.Returns("good");
        good.Name.Returns("Good");
        good.ProbeAsync(Arg.Any<CancellationToken>())
            .Returns(new Capability("good", "Good", CapabilityState.Available));

        var bad = Substitute.For<ICapabilityProbe>();
        bad.Id.Returns("bad");
        bad.Name.Returns("Bad");
        bad.ProbeAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("no driver"));

        await _registry.ProbeAllAsync([good, bad], TestContext.Current.CancellationToken);

        _registry.IsAvailable("good").ShouldBeTrue();
        var failed = _registry.Get("bad").ShouldNotBeNull();
        failed.State.ShouldBe(CapabilityState.Unavailable);
        failed.Reason.ShouldNotBeNull().ShouldContain("no driver");
    }
}
