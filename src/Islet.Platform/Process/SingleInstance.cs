namespace Islet.Platform.Process;

public enum InstanceCommand
{
    ShowSettings,
    Quit,
    DevCrash,
    ShowAgentSettings,
    ShowPetSettings,
    ShowControlsSettings,
    ShowStatusSettings,
    ShowHistorySettings,
    ShowCalendarSettings,
    ShowNotificationSettings,
    FindPet,
    DevAction,
}

/// <summary>
/// One Islet per sign-in session. A second launch signals the first through named events and exits.
/// (Full argument forwarding over the secured pipe arrives with PLT-03.)
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private const string Prefix = @"Local\Islet.";

    private readonly Mutex _mutex;
    private readonly Dictionary<InstanceCommand, EventWaitHandle> _events;
    private readonly List<RegisteredWaitHandle> _waits = [];
    private bool _owned;

    private SingleInstance(Mutex mutex, bool owned, Dictionary<InstanceCommand, EventWaitHandle> events)
    {
        _mutex = mutex;
        _owned = owned;
        _events = events;
    }

    public bool IsFirst => _owned;

    /// <summary>Tries to become the instance, waiting up to <paramref name="wait"/> (used after a crash restart).</summary>
    public static SingleInstance Acquire(TimeSpan wait)
    {
        var mutex = new Mutex(initiallyOwned: false, Prefix + "Instance");
        bool owned;
        try
        {
            owned = mutex.WaitOne(wait);
        }
        catch (AbandonedMutexException)
        {
            // The previous instance died without releasing it; we own it now.
            owned = true;
        }

        var events = Enum.GetValues<InstanceCommand>().ToDictionary(
            c => c,
            c => new EventWaitHandle(false, EventResetMode.AutoReset, Prefix + "Command." + c));
        return new SingleInstance(mutex, owned, events);
    }

    /// <summary>Second instance: ask the first one to do something.</summary>
    public void Signal(InstanceCommand command) => _events[command].Set();

    /// <summary>First instance: run <paramref name="onCommand"/> on a pool thread whenever a command arrives.</summary>
    public void Listen(Action<InstanceCommand> onCommand)
    {
        ArgumentNullException.ThrowIfNull(onCommand);
        foreach (var (command, handle) in _events)
        {
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(
                handle,
                (_, _) => onCommand(command),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false));
        }
    }

    /// <summary>Call on the thread that acquired the instance (the UI thread).</summary>
    public void Dispose()
    {
        foreach (var wait in _waits)
        {
            wait.Unregister(null);
        }

        _waits.Clear();
        if (_owned)
        {
            _owned = false;
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Released from another thread; Windows frees it when the process exits.
            }
        }

        _mutex.Dispose();
        foreach (var handle in _events.Values)
        {
            handle.Dispose();
        }
    }
}
