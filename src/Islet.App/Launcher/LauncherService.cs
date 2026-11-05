using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.Core.Launcher;
using Islet.Platform.Launcher;
using Islet.Platform.Shell;
using Microsoft.Extensions.Logging;

namespace Islet.App.Launcher;

/// <summary>
/// TLS-23 to 25: what the Tools box searches (installed apps, later Settings pages) and opens.
/// Queries are never logged or stored; only what was opened is counted, for ranking.
/// Calls run on the UI thread.
/// </summary>
public sealed class LauncherService(AppIndex index, LaunchHistory history, TimeProvider time, ILogger<LauncherService> logger) : IDisposable
{
    private readonly Dictionary<string, ImageSource?> _icons = new(StringComparer.Ordinal);
    private Dictionary<string, LaunchStats>? _history;

    /// <summary>Settings pages searched alongside the apps (TLS-25).</summary>
    public IReadOnlyList<AppEntry> Extra { get; set; } = [];

    public int AppCount => index.Entries.Count;

    public void Start()
    {
        Extra = SettingsCatalog.All;
        index.Start();
    }

    /// <summary>The box was opened: re-read the apps if the list is old (a Store install doesn't touch Start's folders).</summary>
    public void Opened() => index.Refresh(TimeSpan.FromMinutes(10));

    public List<RankedEntry> Search(string query, int max = 5)
    {
        _history ??= history.Load();
        return Ranker.Rank(query, index.Entries.Concat(Extra), _history, time.GetUtcNow(), max);
    }

    public bool Launch(AppEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!AppIndex.Launch(entry))
        {
            logger.LogWarning("Launcher: a {Kind} entry didn't start", entry.Kind);
            return false;
        }

        history.Record(entry.Target, time.GetUtcNow());
        _history = null;
        logger.LogInformation("Launcher: opened a {Kind} entry", entry.Kind);
        return true;
    }

    /// <summary>The app's icon from the shell (cached), or null for a Settings page or when there is none.</summary>
    public ImageSource? Icon(AppEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Kind == AppKind.Setting)
        {
            return null;
        }

        if (_icons.TryGetValue(entry.Target, out var cached))
        {
            return cached;
        }

        ImageSource? icon = null;
        if (ShellImages.For($"shell:AppsFolder\\{entry.Target}", 32, iconOnly: true) is { } image)
        {
            var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Pbgra32, null, image.Bgra, image.Stride);
            bitmap.Freeze();
            icon = bitmap;
        }

        _icons[entry.Target] = icon;
        return icon;
    }

    public void Dispose() => index.Dispose();
}
