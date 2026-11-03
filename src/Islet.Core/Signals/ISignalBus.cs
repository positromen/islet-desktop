namespace Islet.Core.Signals;

/// <summary>
/// Typed in-process pub/sub. Producers are reference-counted: the first subscriber of a
/// signal type starts its producers and the last one leaving stops them.
/// </summary>
public interface ISignalBus
{
    /// <summary>Delivers a signal to every current subscriber. Never blocks.</summary>
    void Publish<T>(T signal);

    /// <summary>Subscribes to <typeparamref name="T"/>. Dispose the subscription to leave.</summary>
    SignalSubscription<T> Subscribe<T>(SignalSubscriptionOptions? options = null);

    /// <summary>Registers a producer. Dispose the result to unregister (and stop it if running).</summary>
    IDisposable RegisterProducer<T>(ISignalProducer<T> producer);

    /// <summary>Names of producers that are running right now (for the HUD and diagnostics).</summary>
    IReadOnlyList<string> ActiveProducers { get; }
}

/// <summary>Where a producer publishes its signals.</summary>
public interface ISignalSink<in T>
{
    void Publish(T signal);
}

/// <summary>
/// A source of signals that only does work while somebody listens.
/// <see cref="Start"/> and <see cref="Stop"/> must return quickly; do slow work on a background task.
/// </summary>
public interface ISignalProducer<T>
{
    string Name { get; }

    void Start(ISignalSink<T> sink);

    void Stop();
}

/// <summary>Per-subscriber buffer. When it is full the oldest signal is dropped.</summary>
public sealed record SignalSubscriptionOptions(int Capacity = 64);
