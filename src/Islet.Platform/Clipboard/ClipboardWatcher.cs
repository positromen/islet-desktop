using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using Islet.Core.Clipboard;
using Islet.Platform.Input;
using Microsoft.Extensions.Logging;

namespace Islet.Platform.Clipboard;

/// <summary>One clipboard change: its sequence number and whether its app marked it secret.</summary>
public readonly record struct ClipboardChange(uint Sequence, bool Sensitive);

/// <summary>
/// TLS-01 / PLT-04: AddClipboardFormatListener on the hook thread's message window. Each change is
/// checked for the "keep out of history" markers before anything else is touched; the content
/// itself is read later, by the app, and only for changes that aren't marked. Runs only while
/// clipboard history is on.
/// </summary>
public sealed class ClipboardWatcher(HookThread hooks, ILogger<ClipboardWatcher> logger) : IDisposable
{
    private readonly uint _exclude = PInvoke.RegisterClipboardFormat(ClipboardPolicy.ExcludeFormat);
    private readonly uint _viewerIgnore = PInvoke.RegisterClipboardFormat(ClipboardPolicy.ViewerIgnoreFormat);
    private readonly uint _history = PInvoke.RegisterClipboardFormat(ClipboardPolicy.HistoryFormat);
    private bool _listening;

    /// <summary>Raised on the hook thread; handlers must only hand the work on.</summary>
    public event EventHandler<ClipboardChange>? Changed;

    /// <summary>The current clipboard's sequence number (an app's own writes can be told apart by it).</summary>
    public static uint Sequence => PInvoke.GetClipboardSequenceNumber();

    public Task StartAsync() => hooks.InvokeAsync(() =>
    {
        if (!_listening && PInvoke.AddClipboardFormatListener(hooks.Window))
        {
            _listening = true;
            hooks.ClipboardUpdated += OnUpdated;
            logger.LogInformation("Clipboard listener on");
        }

        return true;
    });

    public Task StopAsync() => hooks.InvokeAsync(() =>
    {
        if (_listening)
        {
            hooks.ClipboardUpdated -= OnUpdated;
            PInvoke.RemoveClipboardFormatListener(hooks.Window);
            _listening = false;
            logger.LogInformation("Clipboard listener off");
        }

        return true;
    });

    public void Dispose() => _ = StopAsync();

    private void OnUpdated() => Changed?.Invoke(this, new ClipboardChange(Sequence, IsSensitive()));

    // Presence checks need no OpenClipboard; only the history DWORD has to be read.
    private bool IsSensitive()
    {
        var exclude = PInvoke.IsClipboardFormatAvailable(_exclude);
        var viewerIgnore = PInvoke.IsClipboardFormatAvailable(_viewerIgnore);
        uint? history = PInvoke.IsClipboardFormatAvailable(_history) ? ReadDword(_history) ?? 0 : null;
        return ClipboardPolicy.IsSensitive(exclude, viewerIgnore, history);
    }

    // Unreadable counts as "keep out" (the caller treats null as 0).
    private unsafe uint? ReadDword(uint format)
    {
        if (!PInvoke.OpenClipboard(hooks.Window))
        {
            return null;
        }

        try
        {
            var handle = PInvoke.GetClipboardData(format);
            if (handle.IsNull)
            {
                return null;
            }

            var global = new HGLOBAL(handle.Value);
            var data = PInvoke.GlobalLock(global);
            if (data is null)
            {
                return null;
            }

            try
            {
                return PInvoke.GlobalSize(global) >= 4 ? *(uint*)data : null;
            }
            finally
            {
                PInvoke.GlobalUnlock(global);
            }
        }
        finally
        {
            PInvoke.CloseClipboard();
        }
    }
}
