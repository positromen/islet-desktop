using System.Globalization;
using System.IO;
using System.Windows.Threading;
using Islet.App.Motion;
using Islet.Core.Activities;
using Islet.Core.Tools;
using Islet.Platform.Audio;
using Microsoft.Extensions.Logging;

namespace Islet.App.Tools;

/// <summary>One saved memo.</summary>
public sealed record VoiceMemo(string Path, DateTime Created, long Bytes)
{
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>
/// TLS-18: voice memos in Documents\Islet\Voice memos. Recording shows a live red item in the island
/// for as long as the microphone is open; memos can be renamed and deleted (to the Recycle Bin).
/// Logs lengths only, never names. Calls run on the UI thread.
/// </summary>
public sealed class VoiceMemoService(IActivityEngine activities, TimeProvider time, ILogger<VoiceMemoService> logger) : IDisposable
{
    public const string ActivityId = "tools.memo";

    private readonly MemoRecorder _recorder = new();
    private DispatcherTimer? _timer;
    private DateTimeOffset _started;

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Islet", "Voice memos");

    public bool Recording => _recorder.Recording;

    /// <summary>Why the last start failed (no mic, privacy setting), else null.</summary>
    public string? Problem { get; private set; }

    /// <summary>Raised after recording starts or stops, or the list changes.</summary>
    public event EventHandler? Changed;

    public Task ToggleAsync() => Recording ? StopAsync() : StartAsync();

    public async Task StartAsync()
    {
        if (Recording)
        {
            return;
        }

        var start = await _recorder.StartAsync(Folder, MemoNames.ForNew(time.GetLocalNow()));
        Problem = start.Problem;
        if (start.File is null)
        {
            logger.LogInformation("Voice memo: recording didn't start ({Problem})", start.Problem);
            activities.Post(new ActivityRequest(ActivityId, "tools", ActivityPriority.Normal, "Can't record", start.Problem, "", Duration: TimeSpan.FromSeconds(5), CoalesceKey: ActivityId));
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }

        _started = time.GetUtcNow();
        _timer ??= UiTimers.Create(TimeSpan.FromSeconds(1), (_, _) => Announce(), System.Windows.Application.Current.Dispatcher);
        UiTimers.Start(_timer);
        logger.LogInformation("Voice memo: recording");
        Announce();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task<string?> StopAsync()
    {
        if (!Recording)
        {
            return null;
        }

        if (_timer is not null)
        {
            UiTimers.Stop(_timer);
        }

        var length = time.GetUtcNow() - _started;
        var file = await _recorder.StopAsync();
        activities.Dismiss(ActivityId);
        logger.LogInformation("Voice memo: {Result} after {Seconds:0} s", file is null ? "nothing saved" : "saved", length.TotalSeconds);
        if (file is not null)
        {
            activities.Post(new ActivityRequest(ActivityId + ".saved", "tools", ActivityPriority.Low, "Memo saved", Clock(length), "", Duration: TimeSpan.FromSeconds(4)));
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return file;
    }

    /// <summary>Saved memos, newest first.</summary>
    public static IReadOnlyList<VoiceMemo> List()
    {
        if (!Directory.Exists(Folder))
        {
            return [];
        }

        return [.. new DirectoryInfo(Folder).EnumerateFiles("*" + MemoNames.Extension)
            .OrderByDescending(f => f.CreationTimeUtc)
            .Select(f => new VoiceMemo(f.FullName, f.CreationTime, f.Length))];
    }

    /// <summary>Renames a memo; returns null on success, else why not.</summary>
    public string? Rename(VoiceMemo memo, string wanted)
    {
        ArgumentNullException.ThrowIfNull(memo);
        if (MemoNames.Rename(wanted, out var problem) is not { } name)
        {
            return problem;
        }

        var target = Path.Combine(Path.GetDirectoryName(memo.Path)!, name);
        if (string.Equals(target, memo.Path, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (File.Exists(target))
        {
            return "A memo already has that name.";
        }

        try
        {
            File.Move(memo.Path, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "That memo is in use or can't be renamed.";
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return null;
    }

    /// <summary>Moves a memo to the Recycle Bin, so a slip can be undone.</summary>
    public bool Delete(VoiceMemo memo)
    {
        ArgumentNullException.ThrowIfNull(memo);
        try
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(memo.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return false;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void Dispose()
    {
        _recorder.Dispose();
    }

    private static string Clock(TimeSpan t) => t.TotalHours >= 1
        ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
        : t.ToString(@"m\:ss", CultureInfo.InvariantCulture);

    private void Announce() =>
        activities.Post(new ActivityRequest(ActivityId, "tools", ActivityPriority.Normal, "Recording", Clock(time.GetUtcNow() - _started), "", GlowColor: "#FF3B30", CoalesceKey: ActivityId));
}
