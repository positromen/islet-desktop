namespace Islet.Core.Diagnostics;

public sealed record RecentProblem(DateTimeOffset Time, string Level, string Message);

/// <summary>
/// The last log lines (for crash files) and recent warnings and errors (for diagnostics).
/// The App's log sink feeds it; Core and views only read it.
/// </summary>
public interface IRecentLog
{
    IReadOnlyList<string> Lines { get; }

    IReadOnlyList<RecentProblem> Problems { get; }
}

public sealed class RecentLog : IRecentLog
{
    public const int LineCapacity = 200;
    public const int ProblemCapacity = 50;

    private readonly RingBuffer<string> _lines = new(LineCapacity);
    private readonly RingBuffer<RecentProblem> _problems = new(ProblemCapacity);

    public IReadOnlyList<string> Lines => _lines.Snapshot();

    public IReadOnlyList<RecentProblem> Problems => _problems.Snapshot();

    public void AddLine(string line) => _lines.Add(line);

    public void AddProblem(RecentProblem problem) => _problems.Add(problem);
}
