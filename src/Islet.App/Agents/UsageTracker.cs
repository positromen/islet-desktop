using System.Diagnostics;
using System.IO;
using Islet.Core;
using Islet.Core.Agents.Usage;
using Microsoft.Extensions.Logging;

namespace Islet.App.Agents;

/// <summary>
/// AGT-19 to 22: keeps Claude Code's token use current. Reads only the new part of each transcript
/// (offsets in SQLite), in the background, at start and a few seconds after a session file changes;
/// then rebuilds the summary for today, 7 and 30 days. Logs counts only, never paths or projects.
/// </summary>
public sealed class UsageTracker(UsageStore store, IsletPaths paths, TimeProvider time, ILogger<UsageTracker> logger) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private FileSystemWatcher? _watcher;
    private Timer? _debounce;
    private Timer? _midnight;

    public static string Transcripts => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "projects");

    public PriceTable Prices { get; } = PriceTable.Load(Path.Combine(paths.Root, "pricing.json"));

    public UsageSummary? Summary { get; private set; }

    /// <summary>Raised on a worker thread after the summary is rebuilt.</summary>
    public event EventHandler? Changed;

    public void Start()
    {
        if (Directory.Exists(Transcripts))
        {
            _watcher = new FileSystemWatcher(Transcripts, "*.jsonl")
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            };
            _watcher.Changed += (_, _) => Soon();
            _watcher.Created += (_, _) => Soon();
            _watcher.EnableRaisingEvents = true;
        }

        // The day rolls over even when nothing is written: rebuild every ten minutes.
        _midnight = new Timer(_ => _ = RefreshAsync(), null, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10));
        _ = Task.Run(RefreshAsync);
    }

    /// <summary>Reads what's new and rebuilds the summary; safe to call any time.</summary>
    public async Task RefreshAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var watch = Stopwatch.StartNew();
            var added = 0;
            var files = 0;
            if (Directory.Exists(Transcripts))
            {
                foreach (var file in Directory.EnumerateFiles(Transcripts, "*.jsonl", SearchOption.AllDirectories))
                {
                    try
                    {
                        var offset = store.OffsetOf(file);
                        var length = new FileInfo(file).Length;
                        if (length == offset)
                        {
                            continue;
                        }

                        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
                        var (replies, next) = TranscriptUsage.ReadFrom(stream, offset);
                        added += store.Add(file, replies, next);
                        files++;
                    }
                    catch (IOException)
                    {
                        // Being rotated or deleted: next time.
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // Not ours to read.
                    }
                }
            }

            var now = time.GetUtcNow();
            store.Prune(now);
            Summary = UsageSummary.Build(store.Since(now - TimeSpan.FromDays(31)), Prices, now, TimeZoneInfo.Local);
            if (files > 0)
            {
                logger.LogDebug("Usage: {Replies} replies from {Files} transcript(s) in {Ms} ms", added, files, watch.ElapsedMilliseconds);
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException)
        {
            logger.LogWarning("Usage: couldn't read transcripts ({Error})", ex.GetType().Name);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce?.Dispose();
        _midnight?.Dispose();
        _gate.Dispose();
    }

    // A reply is written over several quick appends: read once, three seconds after the last.
    private void Soon()
    {
        _debounce ??= new Timer(_ => _ = RefreshAsync(), null, Timeout.Infinite, Timeout.Infinite);
        _debounce.Change(TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
    }
}
