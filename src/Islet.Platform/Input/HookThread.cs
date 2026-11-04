using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.WindowsAndMessaging;
using Microsoft.Extensions.Logging;

namespace Islet.Platform.Input;

/// <summary>
/// SPEC §3.4: one dedicated thread with its own message loop and a message-only window for
/// RegisterHotKey, SetWinEventHook, low-level hooks and the clipboard listener. Handlers run on
/// this thread and must only enqueue work (Windows drops slow low-level hooks).
/// </summary>
public sealed class HookThread : IDisposable
{
    private const uint WorkMessage = PInvoke.WM_APP + 1;

    private readonly ILogger<HookThread> _logger;
    private readonly ConcurrentQueue<Action> _work = new();
    private readonly ManualResetEventSlim _ready = new();
    private readonly Thread _thread;
    private readonly WNDPROC _windowProc;
    private HWND _window;
    private Exception? _startError;

    public HookThread(ILogger<HookThread> logger)
    {
        _logger = logger;
        _windowProc = WindowProc;
        _thread = new Thread(Run) { IsBackground = true, Name = "Islet hook thread" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait();
        if (_startError is not null)
        {
            throw new InvalidOperationException("The hook thread couldn't start.", _startError);
        }
    }

    /// <summary>WM_HOTKEY arrived; argument is the hotkey id. Raised on the hook thread.</summary>
    internal event Action<int>? HotkeyPressed;

    /// <summary>PET-16: a WM_INPUT from the keyboard arrived (only while raw keyboard input is registered). Raised on the hook thread.</summary>
    internal event Action? RawKeyboardEvent;

    /// <summary>TLS-01: WM_CLIPBOARDUPDATE (only while a clipboard listener is registered). Raised on the hook thread.</summary>
    internal event Action? ClipboardUpdated;

    internal HWND Window => _window;

    /// <summary>Runs <paramref name="action"/> on the hook thread and waits for its result.</summary>
    public Task<T> InvokeAsync<T>(Func<T> action)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Enqueue(() =>
        {
            try
            {
                done.SetResult(action());
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        });
        if (!PInvoke.PostMessage(_window, WorkMessage, default, default))
        {
            done.TrySetException(new Win32Exception(Marshal.GetLastPInvokeError(), "PostMessage to the hook thread failed"));
        }

        return done.Task;
    }

    public void Dispose()
    {
        if (_window != HWND.Null)
        {
            PInvoke.PostMessage(_window, PInvoke.WM_CLOSE, default, default);
            _thread.Join(TimeSpan.FromSeconds(2));
        }

        _ready.Dispose();
    }

    private unsafe void Run()
    {
        const string className = "Islet.HookThread";
        try
        {
            var module = PInvoke.GetModuleHandle((string?)null);
            fixed (char* name = className)
            {
                var windowClass = new WNDCLASSEXW
                {
                    cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                    lpfnWndProc = _windowProc,
                    hInstance = (HINSTANCE)module.DangerousGetHandle(),
                    lpszClassName = name,
                };
                if (PInvoke.RegisterClassEx(in windowClass) == 0)
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "RegisterClassEx failed");
                }
            }

            // HWND_MESSAGE (-3): a message-only window, invisible and never enumerated.
            _window = PInvoke.CreateWindowEx(0, className, "Islet hooks", 0, 0, 0, 0, 0, new HWND(-3), null, module, null);
            if (_window == HWND.Null)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "CreateWindowEx failed");
            }
        }
        catch (Exception ex) when (ex is Win32Exception or DllNotFoundException)
        {
            _startError = ex;
            _ready.Set();
            return;
        }

        _ready.Set();
        _logger.LogInformation("Hook thread started");

        while (PInvoke.GetMessage(out var message, HWND.Null, 0, 0) > 0)
        {
            PInvoke.TranslateMessage(in message);
            PInvoke.DispatchMessage(in message);
        }

        PInvoke.UnregisterClass(className, null);
        _logger.LogInformation("Hook thread stopped");
    }

    private LRESULT WindowProc(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case PInvoke.WM_HOTKEY:
                HotkeyPressed?.Invoke((int)wParam.Value);
                return default;
            case PInvoke.WM_INPUT:
                // Only counted, never read: the event says a key moved, not which one.
                RawKeyboardEvent?.Invoke();
                return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
            case PInvoke.WM_CLIPBOARDUPDATE:
                ClipboardUpdated?.Invoke();
                return default;
            case WorkMessage:
                while (_work.TryDequeue(out var action))
                {
                    action();
                }

                return default;
            case PInvoke.WM_CLOSE:
                PInvoke.DestroyWindow(hwnd);
                return default;
            case PInvoke.WM_DESTROY:
                _window = HWND.Null;
                PInvoke.PostQuitMessage(0);
                return default;
            default:
                return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
        }
    }
}
