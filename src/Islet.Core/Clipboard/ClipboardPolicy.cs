namespace Islet.Core.Clipboard;

/// <summary>
/// PLT-04: what the clipboard history never keeps. Apps that copy secrets (password managers, some
/// browsers' password fields) mark the copy with one of these formats; Islet checks them before it
/// reads anything, and skips the item entirely.
/// </summary>
public static class ClipboardPolicy
{
    /// <summary>"Don't let clipboard monitors see this" (Windows clipboard history and cloud sync honour it).</summary>
    public const string ExcludeFormat = "ExcludeClipboardContentFromMonitorProcessing";

    /// <summary>The older convention, from clipboard viewer days.</summary>
    public const string ViewerIgnoreFormat = "Clipboard Viewer Ignore";

    /// <summary>A DWORD; 0 means "keep this out of clipboard history".</summary>
    public const string HistoryFormat = "CanIncludeInClipboardHistory";

    /// <summary>True when the copy must not be recorded.</summary>
    public static bool IsSensitive(bool exclude, bool viewerIgnore, uint? canIncludeInHistory) =>
        exclude || viewerIgnore || canIncludeInHistory == 0;
}

/// <summary>TLS-01 / PLT-04: the owner's clipboard history switches.</summary>
public sealed record ClipboardSettings
{
    public const int MinItems = 10;
    public const int MaxItemsLimit = 2_000;

    /// <summary>Clipboard history on (the watcher runs only while this is on).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Incognito: copies aren't recorded until it's turned off.</summary>
    public bool Paused { get; set; }

    /// <summary>Unpinned items kept (the oldest go first).</summary>
    public int MaxItems { get; set; } = 200;

    /// <summary>Unpinned items older than this are removed.</summary>
    public int MaxDays { get; set; } = 30;

    /// <summary>ACT-04: a brief "Copied" banner with the type (never the content).</summary>
    public bool ShowCopied { get; set; } = true;

    /// <summary>TLS-26: a link's title and picture, fetched only when the owner hovers it.</summary>
    public bool LinkPreviews { get; set; } = true;

    public ClipboardSettings Normalized() => this with
    {
        MaxItems = Math.Clamp(MaxItems, MinItems, MaxItemsLimit),
        MaxDays = Math.Clamp(MaxDays, 1, 365),
    };
}
