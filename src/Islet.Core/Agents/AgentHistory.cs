using System.Globalization;
using Islet.Core.Storage;

namespace Islet.Core.Agents;

public sealed record AgentHistoryEntry(string SessionId, string Project, DateTimeOffset At, string Event, string? Summary);

public sealed record AgentHistorySession(string Id, string Agent, string Project, DateTimeOffset Started, DateTimeOffset Last, string State, string? LastMessage);

/// <summary>
/// AGT-17 / PLT-10: agent sessions, events and decisions in SQLite, kept for a set number of
/// days and searchable. Stores what the island showed (verbs, truncated commands, the 140-character
/// reply preview), never file contents, prompts or the owner's notes.
/// </summary>
public sealed class AgentHistory(IIsletDatabase database, TimeProvider time)
{
    public static StorageMigration Migration { get; } = new(3, "agent_history", """
        CREATE TABLE agent_sessions (
            id           TEXT PRIMARY KEY NOT NULL,
            agent        TEXT NOT NULL,
            project      TEXT NOT NULL,
            started_utc  TEXT NOT NULL,
            last_utc     TEXT NOT NULL,
            state        TEXT NOT NULL,
            last_message TEXT
        );
        CREATE TABLE agent_events (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            session_id TEXT NOT NULL,
            at_utc     TEXT NOT NULL,
            name       TEXT NOT NULL,
            summary    TEXT
        );
        CREATE INDEX agent_events_session ON agent_events (session_id, at_utc);
        CREATE INDEX agent_events_at ON agent_events (at_utc);
        CREATE TABLE agent_decisions (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            session_id TEXT NOT NULL,
            at_utc     TEXT NOT NULL,
            kind       TEXT NOT NULL,
            outcome    TEXT NOT NULL
        );
        """);

    public void Record(AgentEvent e, AgentSession? session)
    {
        ArgumentNullException.ThrowIfNull(e);
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        if (session is not null)
        {
            using var upsert = connection.CreateCommand();
            upsert.CommandText = """
                INSERT INTO agent_sessions (id, agent, project, started_utc, last_utc, state, last_message)
                VALUES ($id, $agent, $project, $at, $at, $state, $message)
                ON CONFLICT (id) DO UPDATE SET last_utc = $at, state = $state, project = $project,
                    last_message = COALESCE($message, last_message)
                """;
            upsert.Parameters.AddWithValue("$id", session.Id);
            upsert.Parameters.AddWithValue("$agent", session.Agent);
            upsert.Parameters.AddWithValue("$project", session.Project);
            upsert.Parameters.AddWithValue("$at", Stamp(e.At));
            upsert.Parameters.AddWithValue("$state", session.State.ToString());
            upsert.Parameters.AddWithValue("$message", (object?)session.LastMessage ?? DBNull.Value);
            upsert.ExecuteNonQuery();
        }

        using var insert = connection.CreateCommand();
        insert.CommandText = "INSERT INTO agent_events (session_id, at_utc, name, summary) VALUES ($s, $at, $n, $sum)";
        insert.Parameters.AddWithValue("$s", e.SessionId);
        insert.Parameters.AddWithValue("$at", Stamp(e.At));
        insert.Parameters.AddWithValue("$n", e.Name);
        insert.Parameters.AddWithValue("$sum", (object?)Summary(e) ?? DBNull.Value);
        insert.ExecuteNonQuery();
        transaction.Commit();
    }

    public void RecordDecision(string sessionId, DecisionKind kind, string outcome)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO agent_decisions (session_id, at_utc, kind, outcome) VALUES ($s, $at, $k, $o)";
        command.Parameters.AddWithValue("$s", sessionId);
        command.Parameters.AddWithValue("$at", Stamp(time.GetUtcNow()));
        command.Parameters.AddWithValue("$k", kind.ToString());
        command.Parameters.AddWithValue("$o", outcome);
        command.ExecuteNonQuery();
    }

    /// <summary>Newest first. An empty query lists recent events; otherwise matches project, event or summary.</summary>
    public IReadOnlyList<AgentHistoryEntry> Search(string? query, int limit = 200)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT e.session_id, COALESCE(s.project, ''), e.at_utc, e.name, e.summary
            FROM agent_events e LEFT JOIN agent_sessions s ON s.id = e.session_id
            WHERE $q IS NULL OR s.project LIKE $q ESCAPE '\' OR e.summary LIKE $q ESCAPE '\' OR e.name LIKE $q ESCAPE '\'
            ORDER BY e.at_utc DESC, e.id DESC
            LIMIT $limit
            """;
        command.Parameters.AddWithValue("$q", string.IsNullOrWhiteSpace(query) ? DBNull.Value : $"%{Escape(query.Trim())}%");
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        var result = new List<AgentHistoryEntry>();
        while (reader.Read())
        {
            result.Add(new AgentHistoryEntry(reader.GetString(0), reader.GetString(1), Parse(reader.GetString(2)), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4)));
        }

        return result;
    }

    public IReadOnlyList<AgentHistorySession> Sessions(int limit = 50)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, agent, project, started_utc, last_utc, state, last_message FROM agent_sessions ORDER BY last_utc DESC LIMIT $limit";
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        var result = new List<AgentHistorySession>();
        while (reader.Read())
        {
            result.Add(new AgentHistorySession(reader.GetString(0), reader.GetString(1), reader.GetString(2), Parse(reader.GetString(3)), Parse(reader.GetString(4)), reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6)));
        }

        return result;
    }

    /// <summary>Retention: drops everything older than <paramref name="days"/>. Returns the events removed.</summary>
    public int Prune(int days)
    {
        var cutoff = Stamp(time.GetUtcNow() - TimeSpan.FromDays(days));
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM agent_events WHERE at_utc < $c;
            DELETE FROM agent_decisions WHERE at_utc < $c;
            DELETE FROM agent_sessions WHERE last_utc < $c;
            """;
        command.Parameters.AddWithValue("$c", cutoff);
        using var count = connection.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM agent_events WHERE at_utc < $c";
        count.Parameters.AddWithValue("$c", cutoff);
        var removed = Convert.ToInt32(count.ExecuteScalar(), CultureInfo.InvariantCulture);
        command.ExecuteNonQuery();
        transaction.Commit();
        return removed;
    }

    private static string? Summary(AgentEvent e) => e.Name switch
    {
        "PreToolUse" => AgentVerbs.For(e),
        "PostToolUseFailure" => $"{e.ToolName ?? "A tool"} failed",
        "PermissionRequest" => $"Asked to use {e.ToolName ?? "a tool"}",
        "Stop" => e.Message,
        "StopFailure" => e.Error,
        "Notification" => e.NotificationType,
        _ => null,
    };

    private static string Escape(string text) =>
        text.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal);

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
