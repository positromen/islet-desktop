using System.Text.Json;
using System.Text.Json.Serialization;
using Islet.Core.Storage;

namespace Islet.Core.Timers;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TimerBoardState))]
internal sealed partial class TimerJsonContext : JsonSerializerContext;

/// <summary>ACT-02: the timer board saved after every change (SQLite, migration 6), so timers survive a restart.</summary>
public sealed class TimerStore(IIsletDatabase database)
{
    private const string Key = "board";

    public static StorageMigration Migration { get; } = new(6, "timers", """
        CREATE TABLE timer_state (
            key   TEXT PRIMARY KEY NOT NULL,
            value TEXT NOT NULL
        );
        """);

    public TimerBoardState Load()
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM timer_state WHERE key = $k";
        command.Parameters.AddWithValue("$k", Key);
        if (command.ExecuteScalar() is not string json)
        {
            return TimerBoardState.Empty;
        }

        try
        {
            var state = JsonSerializer.Deserialize(json, TimerJsonContext.Default.TimerBoardState);
            return state is null ? TimerBoardState.Empty : state with { Timers = state.Timers ?? [], Stopwatch = state.Stopwatch ?? Stopwatch.Zero };
        }
        catch (JsonException)
        {
            // A damaged row loses the timers, never the app.
            return TimerBoardState.Empty;
        }
    }

    public void Save(TimerBoardState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO timer_state (key, value) VALUES ($k, $v) ON CONFLICT (key) DO UPDATE SET value = $v";
        command.Parameters.AddWithValue("$k", Key);
        command.Parameters.AddWithValue("$v", JsonSerializer.Serialize(state, TimerJsonContext.Default.TimerBoardState));
        command.ExecuteNonQuery();
    }
}
