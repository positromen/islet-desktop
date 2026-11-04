namespace Islet.Core.Clipboard;

/// <summary>
/// TLS-02: the decrypted history in memory, newest first (pinned on top), for search while typing.
/// Search matches every word of the query, case- and accent-insensitive, against the text or file
/// names; a kind filter narrows it. At most <see cref="Cap"/> items are held.
/// </summary>
public sealed class ClipboardHistory
{
    public const int Cap = 2_000;

    private readonly List<ClipboardEntry> _items = [];

    public IReadOnlyList<ClipboardEntry> Items => _items;

    public void Reset(IEnumerable<ClipboardEntry> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items.Clear();
        _items.AddRange(items.Take(Cap));
        Sort();
    }

    /// <summary>A new copy (or a repeat, which moves up).</summary>
    public void Add(ClipboardEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _items.RemoveAll(e => e.Id == entry.Id);
        _items.Insert(0, entry);
        Sort();
        if (_items.Count > Cap)
        {
            _items.RemoveAt(_items.FindLastIndex(e => !e.Pinned) is var last and >= 0 ? last : _items.Count - 1);
        }
    }

    public void Remove(long id) => _items.RemoveAll(e => e.Id == id);

    public void SetPinned(long id, bool pinned)
    {
        var index = _items.FindIndex(e => e.Id == id);
        if (index >= 0)
        {
            _items[index] = _items[index] with { Pinned = pinned };
            Sort();
        }
    }

    public IReadOnlyList<ClipboardEntry> Search(string? query, ClipboardKind? kind = null)
    {
        var words = (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var compare = System.Globalization.CultureInfo.InvariantCulture.CompareInfo;
        const System.Globalization.CompareOptions options = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        return [.. _items.Where(e => (kind is null || e.Kind == kind) && words.All(w => compare.IndexOf(e.Content.SearchText, w, options) >= 0))];
    }

    // Pinned first, then newest.
    private void Sort() => _items.Sort((a, b) => a.Pinned != b.Pinned ? (a.Pinned ? -1 : 1) : b.At.CompareTo(a.At));
}
