using System.Threading.Channels;

namespace Islet.Core.Signals;

/// <summary>A live subscription. Read signals from <see cref="Reader"/>; dispose to unsubscribe.</summary>
public sealed class SignalSubscription<T> : IDisposable
{
    private readonly Channel<T> _channel;
    private Action<SignalSubscription<T>>? _onDispose;

    internal SignalSubscription(Channel<T> channel, Action<SignalSubscription<T>> onDispose)
    {
        _channel = channel;
        _onDispose = onDispose;
    }

    public ChannelReader<T> Reader => _channel.Reader;

    internal bool TryWrite(T signal) => _channel.Writer.TryWrite(signal);

    public void Dispose()
    {
        var onDispose = Interlocked.Exchange(ref _onDispose, null);
        if (onDispose is null)
        {
            return;
        }

        _channel.Writer.TryComplete();
        onDispose(this);
    }
}
