namespace Islet.Core.Island;

/// <summary>One of the island's modes as the owner sees it in the tab row.</summary>
public sealed record IslandTab(string Id, string Title);

/// <summary>
/// CUS-08 / CUS-09: the island's tabs in the owner's order, and which are hidden. Ids not in the
/// saved order keep their default place after the ordered ones; at least one tab always stays.
/// </summary>
public static class IslandTabs
{
    public static IReadOnlyList<IslandTab> Known { get; } =
    [
        new("music", "Music"),
        new("agents", "Agents"),
        new("controls", "Controls"),
        new("status", "Status"),
        new("pet", "Pet"),
        new("calendar", "Calendar"),
        new("tools", "Tools"),
        new("shelf", "Shelf"),
    ];

    /// <summary>All known tabs in the owner's order (saved ids first, the rest in their default order).</summary>
    public static List<IslandTab> Ordered(IReadOnlyList<string>? order)
    {
        var saved = order ?? [];
        return [.. Known.OrderBy(t => saved.IndexOf(t.Id) is var i and >= 0 ? i : saved.Count + Known.ToList().IndexOf(t))];
    }

    /// <summary>The saved order after moving <paramref name="id"/> one place up (-1) or down (+1).</summary>
    public static List<string> Move(IReadOnlyList<string>? order, string id, int step)
    {
        var ids = Ordered(order).Select(t => t.Id).ToList();
        var from = ids.IndexOf(id);
        var to = from + step;
        if (from < 0 || to < 0 || to >= ids.Count)
        {
            return ids;
        }

        (ids[from], ids[to]) = (ids[to], ids[from]);
        return ids;
    }

    /// <summary>The hidden ids after showing or hiding <paramref name="id"/>; the last visible tab can't be hidden.</summary>
    public static List<string> SetVisible(IReadOnlyList<string> hidden, string id, bool visible)
    {
        ArgumentNullException.ThrowIfNull(hidden);
        var result = hidden.Where(h => h != id).ToList();
        if (!visible && Known.Count(t => !result.Contains(t.Id)) > 1)
        {
            result.Add(id);
        }

        return result;
    }

    /// <summary>Sort key for a module id under the saved order (unknown ids keep their registration order after).</summary>
    public static int Rank(IReadOnlyList<string>? order, string id, int defaultOrder) =>
        order is not null && order.IndexOf(id) is var i and >= 0 ? i : 1000 + defaultOrder;

    private static int IndexOf(this IReadOnlyList<string> list, string id)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], id, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}
