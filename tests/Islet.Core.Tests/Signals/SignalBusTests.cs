using Islet.Core.Signals;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.Signals;

public class SignalBusTests
{
    private readonly SignalBus _bus = new(NullLogger<SignalBus>.Instance);

    [Fact]
    public void Published_signal_reaches_every_subscriber()
    {
        using var a = _bus.Subscribe<int>();
        using var b = _bus.Subscribe<int>();

        _bus.Publish(7);

        a.Reader.TryRead(out var fromA).ShouldBeTrue();
        b.Reader.TryRead(out var fromB).ShouldBeTrue();
        fromA.ShouldBe(7);
        fromB.ShouldBe(7);
    }

    [Fact]
    public void Signals_are_routed_by_type()
    {
        using var ints = _bus.Subscribe<int>();

        _bus.Publish("not an int");

        ints.Reader.TryRead(out _).ShouldBeFalse();
    }

    [Fact]
    public void Publishing_without_subscribers_does_nothing()
    {
        Should.NotThrow(() => _bus.Publish(1));
    }

    [Fact]
    public void Producer_starts_with_first_subscriber_and_stops_with_last()
    {
        var producer = new FakeProducer();
        using var registration = _bus.RegisterProducer(producer);
        producer.Starts.ShouldBe(0);

        var first = _bus.Subscribe<int>();
        var second = _bus.Subscribe<int>();
        producer.Starts.ShouldBe(1);
        _bus.ActiveProducers.ShouldBe(["fake"]);

        first.Dispose();
        producer.Stops.ShouldBe(0);

        second.Dispose();
        producer.Stops.ShouldBe(1);
        _bus.ActiveProducers.ShouldBeEmpty();
    }

    [Fact]
    public void Producer_registered_while_subscribed_starts_at_once()
    {
        using var subscription = _bus.Subscribe<int>();
        var producer = new FakeProducer();

        using var registration = _bus.RegisterProducer(producer);

        producer.Starts.ShouldBe(1);
    }

    [Fact]
    public void Unregistering_a_running_producer_stops_it()
    {
        using var subscription = _bus.Subscribe<int>();
        var producer = new FakeProducer();
        var registration = _bus.RegisterProducer(producer);

        registration.Dispose();
        registration.Dispose();

        producer.Stops.ShouldBe(1);
    }

    [Fact]
    public void Producer_publishes_through_its_sink()
    {
        var producer = new FakeProducer();
        using var registration = _bus.RegisterProducer(producer);
        using var subscription = _bus.Subscribe<int>();

        producer.Sink!.Publish(42);

        subscription.Reader.TryRead(out var value).ShouldBeTrue();
        value.ShouldBe(42);
    }

    [Fact]
    public void Full_buffer_drops_the_oldest_signal()
    {
        using var subscription = _bus.Subscribe<int>(new SignalSubscriptionOptions(Capacity: 2));

        _bus.Publish(1);
        _bus.Publish(2);
        _bus.Publish(3);

        subscription.Reader.TryRead(out var first).ShouldBeTrue();
        subscription.Reader.TryRead(out var second).ShouldBeTrue();
        (first, second).ShouldBe((2, 3));
    }

    [Fact]
    public void Disposing_twice_stops_the_producer_once()
    {
        var producer = new FakeProducer();
        using var registration = _bus.RegisterProducer(producer);
        var subscription = _bus.Subscribe<int>();

        subscription.Dispose();
        subscription.Dispose();

        producer.Stops.ShouldBe(1);
        subscription.Reader.Completion.IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public void A_producer_that_throws_on_start_does_not_break_subscribing()
    {
        var producer = new FakeProducer { ThrowOnStart = true };
        using var registration = _bus.RegisterProducer(producer);

        using var subscription = _bus.Subscribe<int>();

        _bus.ActiveProducers.ShouldBeEmpty();
    }

    [Fact]
    public async Task Concurrent_publishers_deliver_every_signal()
    {
        using var subscription = _bus.Subscribe<int>(new SignalSubscriptionOptions(Capacity: 10_000));

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                _bus.Publish(i);
            }
        }, TestContext.Current.CancellationToken)));

        var count = 0;
        while (subscription.Reader.TryRead(out _))
        {
            count++;
        }

        count.ShouldBe(8000);
    }

    private sealed class FakeProducer : ISignalProducer<int>
    {
        public string Name => "fake";

        public int Starts { get; private set; }

        public int Stops { get; private set; }

        public bool ThrowOnStart { get; init; }

        public ISignalSink<int>? Sink { get; private set; }

        public void Start(ISignalSink<int> sink)
        {
            if (ThrowOnStart)
            {
                throw new InvalidOperationException("boom");
            }

            Sink = sink;
            Starts++;
        }

        public void Stop() => Stops++;
    }
}
