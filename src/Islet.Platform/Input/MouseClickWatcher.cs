using System.ComponentModel;
using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.WindowsAndMessaging;
using Microsoft.Extensions.Logging;

namespace Islet.Platform.Input;

/// <summary>
/// ISL-18: a WH_MOUSE_LL hook installed only while something needs it (the expanded island's
/// click-away). The callback only reports the point and returns; consumers must enqueue.
/// </summary>
public sealed class MouseClickWatcher : IDisposable
{
    private readonly HookThread _thread;
    private readonly ILogger<MouseClickWatcher> _logger;
    private readonly HOOKPROC _callback;
    private UnhookWindowsHookExSafeHandle? _hook;
    private Action<int, int>? _onClick;

    public MouseClickWatcher(HookThread thread, ILogger<MouseClickWatcher> logger)
    {
        _thread = thread;
        _logger = logger;
        _callback = HookCallback; // Kept in a field so the GC can't collect the delegate Windows calls.
    }

    public bool IsInstalled => _hook is { IsInvalid: false };

    /// <summary>Starts reporting button-down points (physical pixels) until <see cref="StopAsync"/>.</summary>
    public Task StartAsync(Action<int, int> onClick)
    {
        _onClick = onClick;
        return _thread.InvokeAsync(() =>
        {
            if (IsInstalled)
            {
                return true;
            }

            _hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_MOUSE_LL, _callback, PInvoke.GetModuleHandle((string?)null), 0);
            if (_hook.IsInvalid)
            {
                _logger.LogWarning(new Win32Exception(Marshal.GetLastPInvokeError()), "Mouse hook couldn't be installed");
                _hook.Dispose();
                _hook = null;
                return false;
            }

            _logger.LogDebug("Mouse hook installed");
            return true;
        });
    }

    public Task StopAsync() => _thread.InvokeAsync(() =>
    {
        _onClick = null;
        if (_hook is not null)
        {
            _hook.Dispose(); // UnhookWindowsHookEx
            _hook = null;
            _logger.LogDebug("Mouse hook removed");
        }

        return true;
    });

    public void Dispose() => _ = StopAsync();

    private unsafe LRESULT HookCallback(int code, WPARAM wParam, LPARAM lParam)
    {
        if (code >= 0 && (wParam.Value == PInvoke.WM_LBUTTONDOWN || wParam.Value == PInvoke.WM_RBUTTONDOWN || wParam.Value == PInvoke.WM_MBUTTONDOWN))
        {
            var info = (MSLLHOOKSTRUCT*)lParam.Value;
            _onClick?.Invoke(info->pt.X, info->pt.Y);
        }

        return PInvoke.CallNextHookEx(HHOOK.Null, code, wParam, lParam);
    }
}
