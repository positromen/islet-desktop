using System.Globalization;
using Islet.Core.Storage;

namespace Islet.Core.SystemStatus;

/// <summary>One minute of history: averages of the samples taken in that minute.</summary>
public sealed record MinuteRow(DateTimeOffset Minute, double Cpu, double? Gpu, double Memory, double Upload, double Download);

/// <summary>
/// SYS-15: averages samples per minute, so history writes one row a minute however often the
/// sampler runs. A row comes out when a sample from the next minute arrives.
/// </summary>
public sealed class MinuteAggregator
{
    private DateTimeOffset? _minute;
    private double _cpu;
    private double _gpu;
    private int _gpuCount;
    private double _memory;
    private double _up;
    private double _down;
    private int _count;

    public MinuteRow? Feed(SystemSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        var minute = new DateTimeOffset(sample.At.Year, sample.At.Month, sample.At.Day, sample.At.Hour, sample.At.Minute, 0, sample.At.Offset);
        MinuteRow? done = null;
        if (_minute is { } current && minute != current && _count > 0)
        {
            done = new MinuteRow(current, _cpu / _count, _gpuCount == 0 ? null : _gpu / _gpuCount, _memory / _count, _up / _count, _down / _count);
            (_cpu, _gpu, _gpuCount, _memory, _up, _down, _count) = (0, 0, 0, 0, 0, 0, 0);
        }

        _minute = minute;
        _cpu += sample.CpuPercent;
        if (sample.GpuPercent is { } g)
        {
            _gpu += g;
            _gpuCount++;
        }

        _memory += sample.MemoryPercent;
        _up += sample.UploadBytesPerSecond;
        _down += sample.DownloadBytesPerSecond;
        _count++;
        return done;
    }
}

/// <summary>SYS-15: the per-minute history in SQLite, kept for a day (a ring buffer by age).</summary>
public sealed class SystemHistory(IIsletDatabase database)
{
    public static readonly TimeSpan Keep = TimeSpan.FromHours(24);

    public static StorageMigration Migration { get; } = new(4, "system_history", """
        CREATE TABLE system_minutes (
            minute_utc TEXT PRIMARY KEY NOT NULL,
            cpu        REAL NOT NULL,
            gpu        REAL,
            memory     REAL NOT NULL,
            upload     REAL NOT NULL,
            download   REAL NOT NULL
        );
        """);

    public void Record(MinuteRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO system_minutes (minute_utc, cpu, gpu, memory, upload, download) VALUES ($m, $c, $g, $r, $u, $d)
            ON CONFLICT (minute_utc) DO UPDATE SET cpu = $c, gpu = $g, memory = $r, upload = $u, download = $d
            """;
        command.Parameters.AddWithValue("$m", Stamp(row.Minute));
        command.Parameters.AddWithValue("$c", row.Cpu);
        command.Parameters.AddWithValue("$g", (object?)row.Gpu ?? DBNull.Value);
        command.Parameters.AddWithValue("$r", row.Memory);
        command.Parameters.AddWithValue("$u", row.Upload);
        command.Parameters.AddWithValue("$d", row.Download);
        command.ExecuteNonQuery();
    }

    /// <summary>Rows from <paramref name="since"/> on, oldest first.</summary>
    public IReadOnlyList<MinuteRow> Since(DateTimeOffset since)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT minute_utc, cpu, gpu, memory, upload, download FROM system_minutes WHERE minute_utc >= $s ORDER BY minute_utc";
        command.Parameters.AddWithValue("$s", Stamp(since));
        using var reader = command.ExecuteReader();
        var rows = new List<MinuteRow>();
        while (reader.Read())
        {
            rows.Add(new MinuteRow(
                DateTimeOffset.Parse(reader.GetString(0), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                reader.GetDouble(1),
                reader.IsDBNull(2) ? null : reader.GetDouble(2),
                reader.GetDouble(3),
                reader.GetDouble(4),
                reader.GetDouble(5)));
        }

        return rows;
    }

    /// <summary>Drops rows older than a day before <paramref name="now"/>; returns how many.</summary>
    public int Prune(DateTimeOffset now)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM system_minutes WHERE minute_utc < $c";
        command.Parameters.AddWithValue("$c", Stamp(now - Keep));
        return command.ExecuteNonQuery();
    }

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
