using System.Globalization;
using Islet.Core.Activities;
using Islet.Core.Agents;
using Islet.Core.Storage;

namespace Islet.Core.History;

/// <summary>One line of the unified history: when, which source, what the island said, and a detail.</summary>
public sealed record HistoryItem(DateTimeOffset At, string Source, string Title, string? Detail);

/// <summary>
/// PLT-10: the banners the island showed (SQLite, migration 7), next to the agent history.
/// - Only the title, source and priority are kept: never a subtitle, clipboard text or file contents.
/// - Ambient items, the volume and brightness OSDs and agent activity aren't recorded here. Agent
///   activity has its own, richer history.
/// </summary>
public sealed class ActivityHistory(IIsletDatabase database, AgentHistory agents, TimeProvider time)
{
    private static readonly HashSet<string> NotRecorded = new(StringComparer.Ordinal) { "volume", "brightness", "agent" };

    public static StorageMigration Migration { get; } = new(7, "activity_history", """
        CREATE TABLE activity_log (
            id       INTEGER PRIMARY KEY AUTOINCREMENT,
            at_utc   TEXT NOT NULL,
            source   TEXT NOT NULL,
            priority TEXT NOT NULL,
            title    TEXT NOT NULL
        );
        CREATE INDEX activity_log_at ON activity_log (at_utc);
        """);

    public static bool ShouldRecord(ActivityRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Priority != ActivityPriority.Ambient && !NotRecorded.Contains(request.Source);
    }

    public void Record(ActivityRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!ShouldRecord(request))
        {
            return;
        }

        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO activity_log (at_utc, source, priority, title) VALUES ($at, $s, $p, $t)";
        command.Parameters.AddWithValue("$at", Stamp(time.GetUtcNow()));
        command.Parameters.AddWithValue("$s", request.Source);
        command.Parameters.AddWithValue("$p", request.Priority.ToString());
        command.Parameters.AddWithValue("$t", request.Title);
        command.ExecuteNonQuery();
    }

    /// <summary>Banners and agent events together, newest first; an empty query lists the most recent.</summary>
    public IReadOnlyList<HistoryItem> Search(string? query, int limit = 200)
    {
        var banners = new List<HistoryItem>();
        using (var connection = database.Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT at_utc, source, priority, title FROM activity_log
                WHERE $q IS NULL OR title LIKE $q ESCAPE '\' OR source LIKE $q ESCAPE '\'
                ORDER BY at_utc DESC, id DESC
                LIMIT $limit
                """;
            command.Parameters.AddWithValue("$q", string.IsNullOrWhiteSpace(query) ? DBNull.Value : $"%{Escape(query.Trim())}%");
            command.Parameters.AddWithValue("$limit", limit);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                banners.Add(new HistoryItem(Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(3), reader.GetString(2) == nameof(ActivityPriority.Normal) ? null : reader.GetString(2)));
            }
        }

        var agentItems = agents.Search(query, limit).Select(e => new HistoryItem(e.At, "agent", e.Summary ?? e.Event, string.IsNullOrEmpty(e.Project) ? null : e.Project));
        return [.. banners.Concat(agentItems).OrderByDescending(i => i.At).Take(limit)];
    }

    /// <summary>Retention, with the agent history's setting: drops banners older than <paramref name="days"/>.</summary>
    public int Prune(int days)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM activity_log WHERE at_utc < $c";
        command.Parameters.AddWithValue("$c", Stamp(time.GetUtcNow() - TimeSpan.FromDays(days)));
        return command.ExecuteNonQuery();
    }

    private static string Escape(string text) =>
        text.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal);

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
