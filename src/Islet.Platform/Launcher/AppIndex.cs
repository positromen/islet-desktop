using System.Diagnostics;
using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.UI.Shell;
using Islet.Core.Launcher;
using Microsoft.Extensions.Logging;

namespace Islet.Platform.Launcher;

/// <summary>
/// TLS-23: every app in Start, read from the shell's Apps folder (desktop shortcuts and packaged
/// apps alike), on its own STA thread. Re-read when a Start-menu folder changes, or when asked
/// and the list is old (a Store install doesn't touch those folders). Logs counts, never names.
/// </summary>
public sealed class AppIndex : IDisposable
{
    private static readonly string[] NotApps = [".url", ".chm", ".txt", ".pdf", ".htm", ".html", ".rtf", ".ini", ".log", ".md"];

    private readonly ILogger<AppIndex> _logger;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly Lock _gate = new();
    private Timer? _debounce;
    private IReadOnlyList<AppEntry> _entries = [];
    private DateTimeOffset _built;
    private bool _building;

    public AppIndex(ILogger<AppIndex> logger)
    {
        _logger = logger;
    }

    /// <summary>The last complete list (empty until the first read finishes).</summary>
    public IReadOnlyList<AppEntry> Entries => _entries;

    /// <summary>Raised on a worker thread after a read.</summary>
    public event EventHandler? Changed;

    /// <summary>Reads the list in the background and watches the Start-menu folders.</summary>
    public void Start()
    {
        foreach (var folder in new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Environment.GetFolderPath(Environment.SpecialFolder.Programs) })
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            var watcher = new FileSystemWatcher(folder) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
            watcher.Created += (_, _) => Soon();
            watcher.Deleted += (_, _) => Soon();
            watcher.Renamed += (_, _) => Soon();
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }

        Refresh();
    }

    /// <summary>Re-reads if the list is older than <paramref name="maxAge"/> (always when null).</summary>
    public void Refresh(TimeSpan? maxAge = null)
    {
        lock (_gate)
        {
            if (_building || (maxAge is { } age && DateTimeOffset.UtcNow - _built < age))
            {
                return;
            }

            _building = true;
        }

        var thread = new Thread(Build) { IsBackground = true, Name = "Islet app index", Priority = ThreadPriority.BelowNormal };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>Opens an entry: an Apps-folder item through Explorer, a Settings page as a URI.</summary>
    public static bool Launch(AppEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        try
        {
            // The launcher has the foreground; let the app it starts take it.
            _ = PInvoke.AllowSetForegroundWindow(unchecked((uint)-1));
            var start = entry.Kind == AppKind.Setting
                ? new ProcessStartInfo(entry.Target) { UseShellExecute = true }
                : new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{entry.Target}") { UseShellExecute = false };
            using var process = global::System.Diagnostics.Process.Start(start);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Reads the Apps folder now, on the calling thread (which must be STA).</summary>
    public static unsafe List<AppEntry> ReadAppsFolder()
    {
        var entries = new List<AppEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var itemId = typeof(IShellItem).GUID;
        object folderObject;
        fixed (char* path = "shell:AppsFolder")
        {
            PInvoke.SHCreateItemFromParsingName(path, null, &itemId, out folderObject).ThrowOnFailure();
        }

        var folder = (IShellItem)folderObject;
        var bhid = PInvoke.BHID_EnumItems;
        var enumId = typeof(IEnumShellItems).GUID;
        folder.BindToHandler(null, &bhid, &enumId, out var enumPointer);
        var items = (IEnumShellItems)Marshal.GetObjectForIUnknown((nint)enumPointer);
        Marshal.Release((nint)enumPointer);
        var batch = new IShellItem[1];
        while (true)
        {
            uint fetched = 0;
            items.Next(1, batch, &fetched);
            if (fetched == 0)
            {
                break;
            }

            var item = batch[0];
            var name = Name(item, SIGDN.SIGDN_NORMALDISPLAY);
            var target = Name(item, SIGDN.SIGDN_PARENTRELATIVEPARSING);
            Marshal.ReleaseComObject(item);
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(target)
                || name.Contains("uninstall", StringComparison.OrdinalIgnoreCase)
                || NotApps.Any(e => target.EndsWith(e, StringComparison.OrdinalIgnoreCase))
                || !seen.Add(name))
            {
                continue;
            }

            // An AppUserModelID is "PackageFamilyName!AppId"; desktop items are paths or known-folder paths.
            var packaged = target.Contains('!', StringComparison.Ordinal) && !target.Contains('\\', StringComparison.Ordinal);
            entries.Add(new AppEntry(name, target, packaged ? AppKind.Packaged : AppKind.Desktop));
        }

        Marshal.ReleaseComObject(items);
        Marshal.ReleaseComObject(folder);
        return entries;
    }

    public void Dispose()
    {
        foreach (var watcher in _watchers)
        {
            watcher.Dispose();
        }

        _debounce?.Dispose();
    }

    private static unsafe string? Name(IShellItem item, SIGDN kind)
    {
        try
        {
            item.GetDisplayName(kind, out var text);
            var value = text.ToString();
            Marshal.FreeCoTaskMem((nint)text.Value);
            return value;
        }
        catch (COMException)
        {
            return null;
        }
    }

    // Installers write many shortcuts at once: read once, two seconds after the last change.
    private void Soon()
    {
        _debounce ??= new Timer(_ => Refresh(), null, Timeout.Infinite, Timeout.Infinite);
        _debounce.Change(TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);
    }

    private void Build()
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var entries = ReadAppsFolder();
            _entries = entries;
            _built = DateTimeOffset.UtcNow;
            _logger.LogInformation("App index: {Count} apps ({Packaged} packaged) in {Ms} ms", entries.Count, entries.Count(e => e.Kind == AppKind.Packaged), watch.ElapsedMilliseconds);
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "App index: the Apps folder couldn't be read");
        }
        finally
        {
            lock (_gate)
            {
                _building = false;
            }
        }
    }
}
