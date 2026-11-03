using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Islet.Core.Signals;

public sealed class SignalBus(ILogger<SignalBus> logger) : ISignalBus
{
    private readonly ConcurrentDictionary<Type, ITopic> _topics = new();

    public void Publish<T>(T signal) => GetTopic<T>().Publish(signal);

    public SignalSubscription<T> Subscribe<T>(SignalSubscriptionOptions? options = null) =>
        GetTopic<T>().Subscribe(options ?? new SignalSubscriptionOptions());

    public IDisposable RegisterProducer<T>(ISignalProducer<T> producer)
    {
        ArgumentNullException.ThrowIfNull(producer);
        return GetTopic<T>().Register(producer);
    }

    public IReadOnlyList<string> ActiveProducers =>
        [.. _topics.Values.SelectMany(t => t.RunningProducerNames).Order(StringComparer.Ordinal)];

    private Topic<T> GetTopic<T>() => (Topic<T>)_topics.GetOrAdd(typeof(T), _ => new Topic<T>(logger));

    private interface ITopic
    {
        IReadOnlyList<string> RunningProducerNames { get; }
    }

    private sealed class Topic<T>(ILogger logger) : ITopic, ISignalSink<T>
    {
        private readonly Lock _gate = new();
        private readonly List<ProducerEntry> _producers = [];

        // Copy-on-write so Publish never takes the lock.
        private ImmutableArray<SignalSubscription<T>> _subscribers = [];

        public IReadOnlyList<string> RunningProducerNames
        {
            get
            {
                lock (_gate)
                {
                    return [.. _producers.Where(p => p.Running).Select(p => p.Producer.Name)];
                }
            }
        }

        public void Publish(T signal)
        {
            foreach (var subscriber in _subscribers)
            {
                subscriber.TryWrite(signal);
            }
        }

        public SignalSubscription<T> Subscribe(SignalSubscriptionOptions options)
        {
            var channel = Channel.CreateBounded<T>(new BoundedChannelOptions(Math.Max(1, options.Capacity))
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false,
            });
            var subscription = new SignalSubscription<T>(channel, Unsubscribe);

            lock (_gate)
            {
                _subscribers = _subscribers.Add(subscription);
                if (_subscribers.Length == 1)
                {
                    foreach (var entry in _producers)
                    {
                        StartProducer(entry);
                    }
                }
            }

            return subscription;
        }

        public Registration Register(ISignalProducer<T> producer)
        {
            var entry = new ProducerEntry(producer);
            lock (_gate)
            {
                _producers.Add(entry);
                if (_subscribers.Length > 0)
                {
                    StartProducer(entry);
                }
            }

            return new Registration(() =>
            {
                lock (_gate)
                {
                    if (_producers.Remove(entry))
                    {
                        StopProducer(entry);
                    }
                }
            });
        }

        private void Unsubscribe(SignalSubscription<T> subscription)
        {
            lock (_gate)
            {
                var before = _subscribers.Length;
                _subscribers = _subscribers.Remove(subscription);
                if (before > 0 && _subscribers.Length == 0)
                {
                    foreach (var entry in _producers)
                    {
                        StopProducer(entry);
                    }
                }
            }
        }

        private void StartProducer(ProducerEntry entry)
        {
            if (entry.Running)
            {
                return;
            }

            try
            {
                entry.Producer.Start(this);
                entry.Running = true;
                logger.LogDebug("Producer {Producer} started", entry.Producer.Name);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Producer {Producer} failed to start", entry.Producer.Name);
            }
        }

        private void StopProducer(ProducerEntry entry)
        {
            if (!entry.Running)
            {
                return;
            }

            entry.Running = false;
            try
            {
                entry.Producer.Stop();
                logger.LogDebug("Producer {Producer} stopped", entry.Producer.Name);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Producer {Producer} failed to stop", entry.Producer.Name);
            }
        }

        private sealed class ProducerEntry(ISignalProducer<T> producer)
        {
            public ISignalProducer<T> Producer { get; } = producer;

            public bool Running { get; set; }
        }
    }

    internal sealed class Registration(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;

        public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
    }
}
