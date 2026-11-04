using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Islet.Core.Activities;
using Islet.Core.Clipboard;
using Islet.Core.Secrets;
using Islet.Core.Settings;
using Islet.Core.Storage;
using Islet.Platform.Clipboard;
using Microsoft.Extensions.Logging;

namespace Islet.App.ClipHistory;

/// <summary>
/// TLS-01/02/03, ACT-04, PLT-04: clipboard history. The watcher says a copy happened and whether its
/// app marked it secret; unmarked copies are read here (files, then text, then an image), sealed
/// and stored, and shown in the history. Nothing copied is ever logged: logs carry only
/// <see cref="ClipboardContent.Describe"/>. The key lives in Credential Manager.
/// </summary>
public sealed class ClipboardService(ClipboardWatcher watcher, ISecretStore secrets, IIsletDatabase database, ISettingsService settings, IActivityEngine activities, TimeProvider time, ILogger<ClipboardService> logger) : IDisposable
{
    public const string KeyName = "clipboard/key";
    public const string CopiedActivity = "clipboard.copied";

    private readonly ClipboardHistory _history = new();
    private ClipboardCrypto? _crypto;
    private ClipboardStore? _store;
    private bool _on;
    private uint _ownSequence;

    /// <summary>Raised on the UI thread when the history changes.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<ClipboardEntry> Items => _history.Items;

    public bool Enabled => _on;

    public bool Paused => settings.Current.Clipboard.Paused;

    public void Start()
    {
        settings.Changed += OnSettingsChanged;
        watcher.Changed += OnChanged;
        Apply(settings.Current.Clipboard.Normalized());
    }

    public void Dispose()
    {
        settings.Changed -= OnSettingsChanged;
        watcher.Changed -= OnChanged;
        watcher.Dispose();
        _crypto?.Dispose();
    }

    public IReadOnlyList<ClipboardEntry> Search(string? query, ClipboardKind? kind = null) => _history.Search(query, kind);

    /// <summary>Puts an item back on the clipboard (the next copy notice for it is Islet's own and is ignored).</summary>
    public bool Restore(ClipboardEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (DataFor(entry) is not { } data)
        {
            return false;
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(data, copy: true);
                _ownSequence = ClipboardWatcher.Sequence;
                logger.LogDebug("Clipboard: put back an item ({Kind})", entry.Content.Describe());
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(30); // Another app has the clipboard open for a moment.
            }
        }

        return false;
    }

    /// <summary>The OLE data for an item: what pasting or dragging it gives an app (TLS-04).</summary>
    public static DataObject? DataFor(ClipboardEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var data = new DataObject();
        switch (entry.Kind)
        {
            case ClipboardKind.Files:
                var files = new System.Collections.Specialized.StringCollection();
                files.AddRange([.. entry.Content.Files!.Where(File.Exists).Concat(entry.Content.Files!.Where(Directory.Exists))]);
                if (files.Count == 0)
                {
                    return null;
                }

                data.SetFileDropList(files);
                break;
            case ClipboardKind.Image:
                using (var stream = new MemoryStream(entry.Content.Png!))
                {
                    var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    data.SetImage(image);
                    data.SetData("PNG", new MemoryStream(entry.Content.Png!));
                }

                break;
            default:
                data.SetText(entry.Content.Text!);
                break;
        }

        return data;
    }

    public void Delete(long id)
    {
        _store?.Delete(id);
        _history.Remove(id);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetPinned(long id, bool pinned)
    {
        _store?.SetPinned(id, pinned);
        _history.SetPinned(id, pinned);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>"Clear all" (pinned items stay).</summary>
    public void Clear()
    {
        _store?.Clear();
        _history.Reset(_history.Items.Where(e => e.Pinned).ToList());
        logger.LogInformation("Clipboard history cleared");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetPaused(bool paused) => settings.Update(s => s with { Clipboard = s.Clipboard with { Paused = paused } });

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Current.Clipboard != e.Previous.Clipboard)
        {
            Application.Current?.Dispatcher.BeginInvoke(() => Apply(e.Current.Clipboard.Normalized()));
        }
    }

    private void Apply(ClipboardSettings clipboard)
    {
        if (clipboard.Enabled && !_on)
        {
            if (!Open())
            {
                return;
            }

            _on = true;
            _ = watcher.StartAsync();
        }
        else if (!clipboard.Enabled && _on)
        {
            _on = false;
            _ = watcher.StopAsync();
        }

        if (_on)
        {
            Trim(clipboard);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    // The key from Credential Manager (made on first use), then the stored history.
    private bool Open()
    {
        if (_store is not null)
        {
            return true;
        }

        try
        {
            byte[] key;
            if (secrets.Get(KeyName) is { } saved && TryKey(saved) is { } existing)
            {
                key = existing;
            }
            else
            {
                key = ClipboardCrypto.NewKey();
                secrets.Set(KeyName, Convert.ToBase64String(key));
                logger.LogInformation("Clipboard key created in Credential Manager");
            }

            _crypto = new ClipboardCrypto(key);
            _store = new ClipboardStore(database, _crypto);
            _history.Reset(_store.Load(ClipboardHistory.Cap));
            logger.LogInformation("Clipboard history: {Count} items", _history.Items.Count);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or Microsoft.Data.Sqlite.SqliteException)
        {
            logger.LogWarning(ex, "Clipboard history unavailable");
            return false;
        }
    }

    private static byte[]? TryKey(string saved)
    {
        try
        {
            var key = Convert.FromBase64String(saved);
            return key.Length == ClipboardCrypto.KeyBytes ? key : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    // Hook thread → UI thread. Apps often clear and then set the clipboard (two notices), so the
    // read waits until it has been quiet for a moment and takes the last one.
    private void OnChanged(object? sender, ClipboardChange change) => Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        _pending = change;
        _settle ??= Motion.UiTimers.Create(SettleDelay, (_, _) => Settled(), Application.Current.Dispatcher);
        Motion.UiTimers.Stop(_settle);
        Motion.UiTimers.Start(_settle);
    });

    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(120);
    private DispatcherTimer? _settle;
    private ClipboardChange? _pending;

    private void Settled()
    {
        Motion.UiTimers.Stop(_settle!);
        if (_pending is not { } change)
        {
            return;
        }

        _pending = null;
        if (!_on || change.Sequence == _ownSequence)
        {
            return;
        }

        if (change.Sensitive)
        {
            logger.LogDebug("Clipboard: skipped a copy its app marked private");
            return;
        }

        if (settings.Current.Clipboard.Paused)
        {
            return;
        }

        if (Read() is not { } content)
        {
            return;
        }

        Record(content);
    }

    private ClipboardContent? Read()
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    return ClipboardContent.FromFiles(Clipboard.GetFileDropList().Cast<string>());
                }

                if (Clipboard.ContainsText())
                {
                    return ClipboardContent.FromText(Clipboard.GetText());
                }

                if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image)
                {
                    return ClipboardContent.FromImage(Png(image));
                }

                return null;
            }
            catch (COMException)
            {
                Thread.Sleep(40); // The copying app still holds the clipboard.
            }
            catch (Exception ex) when (ex is ExternalException or OutOfMemoryException or NotSupportedException or ArgumentException)
            {
                logger.LogDebug("Clipboard: a copy couldn't be read ({Error})", ex.GetType().Name);
                return null;
            }
        }

        return null;
    }

    private static byte[] Png(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private void Record(ClipboardContent content)
    {
        if (_store is null)
        {
            return;
        }

        try
        {
            var entry = _store.Add(content, time.GetUtcNow());
            _history.Add(entry);
            logger.LogDebug("Clipboard: saved {Item}", content.Describe());
            if (_history.Items.Count(e => !e.Pinned) > settings.Current.Clipboard.Normalized().MaxItems)
            {
                Trim(settings.Current.Clipboard.Normalized());
            }
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
        {
            logger.LogWarning(ex, "Clipboard history write failed");
            return;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        if (settings.Current.Clipboard.ShowCopied)
        {
            Announce(content);
        }
    }

    // ACT-04: "Copied" with the type; the content never appears.
    private void Announce(ClipboardContent content)
    {
        var (glyph, what) = content.Kind switch
        {
            ClipboardKind.Link => ("", "Link"),
            ClipboardKind.Image => ("", "Image"),
            ClipboardKind.Files => ("", content.Files!.Count == 1 ? "1 file" : $"{content.Files.Count} files"),
            _ => ("", "Text"),
        };
        activities.Post(new ActivityRequest(CopiedActivity, "clipboard", ActivityPriority.Low, "Copied", what, glyph, null, TimeSpan.FromSeconds(1.2), CoalesceKey: CopiedActivity));
    }

    private void Trim(ClipboardSettings clipboard)
    {
        if (_store is null)
        {
            return;
        }

        var removed = _store.Trim(clipboard.MaxItems, TimeSpan.FromDays(clipboard.MaxDays), time.GetUtcNow());
        if (removed > 0)
        {
            _history.Reset(_store.Load(ClipboardHistory.Cap));
            logger.LogDebug("Clipboard: retention removed {Count} items", removed);
        }
    }
}
