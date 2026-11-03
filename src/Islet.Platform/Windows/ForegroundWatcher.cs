using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.Accessibility;
using global::Windows.Win32.UI.Shell;
using Islet.Core.Island;
using Islet.Platform.Input;
using Microsoft.Extensions.Logging;

namespace Islet.Platform.Windows;

/// <summary>
/// ISL-07/08 and follow-active-window: SetWinEventHook (foreground + location change) on the hook
/// thread. Callbacks only restart an 80 ms debounce timer; the foreground window is described on
/// a pool thread and <see cref="Changed"/> fires there. Runs only between Start and Stop.
/// </summary>
public sealed class ForegroundWatcher : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(80);

    private readonly HookThread _thread;
    private readonly ILogger<ForegroundWatcher> _logger;
    private readonly WINEVENTPROC _callback;
    private readonly Timer _timer;
    private readonly uint _ownProcess = (uint)Environment.ProcessId;
    private UnhookWinEventSafeHandle? _foregroundHook;
    private UnhookWinEventSafeHandle? _locationHook;
    private uint _locationProcess;
    private readonly HashSet<object> _users = [];

    public ForegroundWatcher(HookThread thread, ILogger<ForegroundWatcher> logger)
    {
        _thread = thread;
        _logger = logger;
        _callback = OnWinEvent; // Field keeps the delegate alive while Windows holds it.
        _timer = new Timer(_ => Evaluate(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public event EventHandler<ForegroundInfo?>? Changed;

    public bool IsRunning => _foregroundHook is not null;

    /// <summary>
    /// The island and Pip each switch the watcher on or off for themselves; it runs while anyone needs it.
    /// </summary>
    public Task UseAsync(object user, bool on)
    {
        ArgumentNullException.ThrowIfNull(user);
        bool needed;
        lock (_users)
        {
            if (on)
            {
                _users.Add(user);
            }
            else
            {
                _users.Remove(user);
            }

            needed = _users.Count > 0;
        }

        return needed ? StartAsync() : StopAsync();
    }

    public Task StartAsync() => _thread.InvokeAsync(() =>
    {
        if (IsRunning)
        {
            return true;
        }

        const uint flags = PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS;
        _foregroundHook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND, null, _callback, 0, 0, flags);
        WatchLocationOf(PInvoke.GetForegroundWindow());
        _logger.LogInformation("Foreground watcher started");
        _timer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        return true;
    });

    public Task StopAsync() => _thread.InvokeAsync(() =>
    {
        _foregroundHook?.Dispose();
        _locationHook?.Dispose();
        _foregroundHook = null;
        _locationHook = null;
        _locationProcess = 0;
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        return true;
    });

    public void Dispose()
    {
        _ = StopAsync();
        _timer.Dispose();
    }

    /// <summary>Describes the current foreground window, or null when there is none worth reporting.</summary>
    public unsafe ForegroundInfo? Describe()
    {
        var hwnd = PInvoke.GetForegroundWindow();
        if (hwnd == HWND.Null || !PInvoke.GetWindowRect(hwnd, out var rect))
        {
            return null;
        }

        uint pid = 0;
        _ = PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        var display = Displays.Displays.ForWindow(hwnd);
        if (display is null)
        {
            return null;
        }

        Span<char> name = stackalloc char[128];
        string className;
        fixed (char* p = name)
        {
            var length = PInvoke.GetClassName(hwnd, p, name.Length);
            className = new string(p, 0, Math.Max(0, length));
        }

        var shellFullscreen = false;
        if (PInvoke.SHQueryUserNotificationState(out var state).Succeeded)
        {
            shellFullscreen = state is QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY
                or QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                or QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE;
        }

        return new ForegroundInfo(
            display.DeviceName,
            new PixelRect(rect.left, rect.top, rect.right, rect.bottom),
            display.Bounds,
            className,
            PInvoke.IsZoomed(hwnd),
            PInvoke.IsIconic(hwnd),
            pid == _ownProcess,
            shellFullscreen);
    }

    /// <summary>
    /// Location changes are hooked for the foreground app's process only, not the whole system
    /// (carets, video players and other windows would wake us constantly). Hook thread only.
    /// </summary>
    private unsafe void WatchLocationOf(HWND foreground)
    {
        uint pid = 0;
        _ = PInvoke.GetWindowThreadProcessId(foreground, &pid);
        if (pid == _locationProcess && _locationHook is not null)
        {
            return;
        }

        _locationHook?.Dispose();
        _locationHook = null;
        _locationProcess = pid;
        if (pid != 0 && pid != _ownProcess)
        {
            _locationHook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_LOCATIONCHANGE, PInvoke.EVENT_OBJECT_LOCATIONCHANGE, null, _callback, pid, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
            _logger.LogDebug("Watching window moves of process {Pid} (hook {Ok})", pid, !_locationHook.IsInvalid);
        }
    }

    private void OnWinEvent(HWINEVENTHOOK hook, uint @event, HWND hwnd, int idObject, int idChild, uint eventThread, uint eventTime)
    {
        if (@event == PInvoke.EVENT_SYSTEM_FOREGROUND)
        {
            // Re-hook outside the callback, on the hook thread's queue.
            var foreground = hwnd;
            _ = _thread.InvokeAsync(() =>
            {
                WatchLocationOf(foreground);
                return true;
            });
        }

        // Location changes fire for carets and every moving window; only the foreground window's own frame matters.
        if (@event == PInvoke.EVENT_OBJECT_LOCATIONCHANGE && (idObject != 0 || hwnd != PInvoke.GetForegroundWindow()))
        {
            return;
        }

        _timer.Change(Debounce, Timeout.InfiniteTimeSpan);
    }

    private void Evaluate()
    {
        try
        {
            Changed?.Invoke(this, Describe());
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Couldn't describe the foreground window");
        }
    }
}
