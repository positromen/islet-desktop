using System.ComponentModel;
using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.WindowsAndMessaging;
using Islet.Core.Controls;
using Microsoft.Extensions.Logging;

namespace Islet.Platform.Input;

/// <summary>
/// CTL-14 (opt-in): a WH_KEYBOARD_LL hook on the HookThread that takes the volume up, down and mute
/// keys away from Windows (so its flyout doesn't appear) and reports them; Islet applies them
/// through Core Audio and shows its own OSD. The callback looks only at the virtual-key code,
/// never logs a key, hands the work off and returns at once; any other key, and any error, passes
/// through. Installed only while the owner's switch is on.
/// </summary>
public sealed class VolumeKeyHook : IDisposable
{
    private readonly HookThread _thread;
    private readonly ILogger<VolumeKeyHook> _logger;
    private readonly HOOKPROC _callback;
    private UnhookWindowsHookExSafeHandle? _hook;
    private Action<VolumeKey>? _onKey;

    public VolumeKeyHook(HookThread thread, ILogger<VolumeKeyHook> logger)
    {
        _thread = thread;
        _logger = logger;
        _callback = HookCallback; // Kept in a field so the GC can't collect the delegate Windows calls.
    }

    public bool IsInstalled => _hook is { IsInvalid: false };

    public Task<bool> StartAsync(Action<VolumeKey> onKey)
    {
        _onKey = onKey;
        return _thread.InvokeAsync(() =>
        {
            if (IsInstalled)
            {
                return true;
            }

            _hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, _callback, PInvoke.GetModuleHandle((string?)null), 0);
            if (_hook.IsInvalid)
            {
                _logger.LogWarning(new Win32Exception(Marshal.GetLastPInvokeError()), "Volume key hook couldn't be installed");
                _hook.Dispose();
                _hook = null;
                return false;
            }

            _logger.LogInformation("Volume keys: Islet's OSD replaces Windows' flyout");
            return true;
        });
    }

    public Task<bool> StopAsync() => _thread.InvokeAsync(() =>
    {
        _onKey = null;
        if (_hook is not null)
        {
            _hook.Dispose(); // UnhookWindowsHookEx
            _hook = null;
            _logger.LogInformation("Volume keys: back to Windows");
        }

        return true;
    });

    public void Dispose() => _ = StopAsync();

    private unsafe LRESULT HookCallback(int code, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (code >= 0 && _onKey is { } onKey && VolumeKeys.For((int)((KBDLLHOOKSTRUCT*)lParam.Value)->vkCode) is { } key)
            {
                var message = (uint)wParam.Value;
                if (message is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN)
                {
                    // Hand off and return: Windows removes slow low-level hooks.
                    ThreadPool.QueueUserWorkItem(_ => onKey(key));
                }

                // Swallow both down and up, so Windows never sees half a key press.
                return new LRESULT(1);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Never break the keyboard: on any error the key goes through to Windows.
            _logger.LogWarning(ex, "Volume key hook error; passing the key through");
        }

        return PInvoke.CallNextHookEx(HHOOK.Null, code, wParam, lParam);
    }
}
