using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.UI.Input.KeyboardAndMouse;
using Islet.Core.Input;
using Microsoft.Extensions.Logging;

namespace Islet.Platform.Input;

/// <summary>Result of registering a shortcut. A conflict never throws; it explains the fix.</summary>
public sealed record HotkeyRegistration(string Name, KeyChord Chord, bool Registered, string? Problem);

/// <summary>ISL-17: RegisterHotKey on the hook thread. Callbacks run on the hook thread; keep them short.</summary>
public sealed class GlobalHotkeys : IDisposable
{
    private const int ErrorHotkeyAlreadyRegistered = 1409;

    private readonly HookThread _thread;
    private readonly ILogger<GlobalHotkeys> _logger;
    private readonly ConcurrentDictionary<int, (string Name, Action Callback)> _handlers = new();
    private int _nextId;

    public GlobalHotkeys(HookThread thread, ILogger<GlobalHotkeys> logger)
    {
        _thread = thread;
        _logger = logger;
        _thread.HotkeyPressed += OnHotkey;
    }

    public async Task<HotkeyRegistration> RegisterAsync(string name, KeyChord chord, Action callback)
    {
        ArgumentNullException.ThrowIfNull(chord);
        var id = Interlocked.Increment(ref _nextId);
        var error = await _thread.InvokeAsync(() =>
        {
            var modifiers = HOT_KEY_MODIFIERS.MOD_NOREPEAT;
            if (chord.Modifiers.HasFlag(KeyModifiers.Alt))
            {
                modifiers |= HOT_KEY_MODIFIERS.MOD_ALT;
            }

            if (chord.Modifiers.HasFlag(KeyModifiers.Control))
            {
                modifiers |= HOT_KEY_MODIFIERS.MOD_CONTROL;
            }

            if (chord.Modifiers.HasFlag(KeyModifiers.Shift))
            {
                modifiers |= HOT_KEY_MODIFIERS.MOD_SHIFT;
            }

            if (chord.Modifiers.HasFlag(KeyModifiers.Windows))
            {
                modifiers |= HOT_KEY_MODIFIERS.MOD_WIN;
            }

            return PInvoke.RegisterHotKey(_thread.Window, id, modifiers, (uint)chord.Key) ? 0 : Marshal.GetLastPInvokeError();
        });

        if (error == 0)
        {
            _handlers[id] = (name, callback);
            _logger.LogInformation("Shortcut {Chord} registered for {Name}", chord, name);
            return new HotkeyRegistration(name, chord, true, null);
        }

        var problem = error == ErrorHotkeyAlreadyRegistered
            ? $"{chord} is taken by another app. Close that app or choose another shortcut."
            : $"Windows didn't accept {chord} (error {error}). Choose another shortcut.";
        if (chord.UsesAltGr)
        {
            problem += " On many non-US keyboards Ctrl+Alt is AltGr, so a Ctrl+Alt shortcut can also block typing.";
        }

        _logger.LogWarning("Shortcut {Chord} for {Name} not registered: error {Error}", chord, name, error);
        return new HotkeyRegistration(name, chord, false, problem);
    }

    public void Dispose()
    {
        _thread.HotkeyPressed -= OnHotkey;
        var ids = _handlers.Keys.ToArray();
        _handlers.Clear();
        _ = _thread.InvokeAsync(() =>
        {
            foreach (var id in ids)
            {
                PInvoke.UnregisterHotKey(_thread.Window, id);
            }

            return true;
        });
    }

    private void OnHotkey(int id)
    {
        if (_handlers.TryGetValue(id, out var handler))
        {
            handler.Callback();
        }
    }
}
