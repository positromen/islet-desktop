using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.Input;
using Microsoft.Extensions.Logging;

namespace Islet.Platform.Input;

/// <summary>
/// PET-16 (opt-in): counts keyboard Raw Input events on the hook thread (RIDEV_INPUTSINK, so it
/// works while other apps have focus). Only the count is kept: no key codes are read, stored or
/// logged. Registered only while the owner's switch is on.
/// </summary>
public sealed class KeyboardActivity(HookThread thread, ILogger<KeyboardActivity> logger) : IDisposable
{
    private long _events;
    private bool _on;

    public long Events => Interlocked.Read(ref _events);

    public Task<bool> SetEnabledAsync(bool on) => thread.InvokeAsync(() =>
    {
        if (on == _on)
        {
            return true;
        }

        var device = new RAWINPUTDEVICE
        {
            usUsagePage = 0x01, // generic desktop
            usUsage = 0x06, // keyboard
            dwFlags = on ? RAWINPUTDEVICE_FLAGS.RIDEV_INPUTSINK : RAWINPUTDEVICE_FLAGS.RIDEV_REMOVE,
            hwndTarget = on ? thread.Window : HWND.Null,
        };
        if (!PInvoke.RegisterRawInputDevices([device], (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
        {
            logger.LogWarning("Raw keyboard input couldn't be {Action} (error {Error})", on ? "registered" : "removed", Marshal.GetLastPInvokeError());
            return false;
        }

        if (on)
        {
            thread.RawKeyboardEvent += OnEvent;
        }
        else
        {
            thread.RawKeyboardEvent -= OnEvent;
        }

        _on = on;
        logger.LogInformation("Typing rate {State}", on ? "on (event counts only)" : "off");
        return true;
    });

    public void Dispose() => _ = SetEnabledAsync(false);

    private void OnEvent() => Interlocked.Increment(ref _events);
}
