using System.Globalization;
using System.IO;
using Islet.Core.Diagnostics;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Display;

namespace Islet.App.Diagnostics;

/// <summary>Feeds the in-memory <see cref="RecentLog"/> used by crash files and the diagnostics page.</summary>
internal sealed class RecentLogSink(RecentLog log) : ILogEventSink
{
    // ":lj" renders strings without quotes, like the file log.
    private readonly MessageTemplateTextFormatter _line = new(
        "{Timestamp:HH:mm:ss.fff} [{Level:u3}] {Message:lj}", CultureInfo.InvariantCulture);

    private readonly MessageTemplateTextFormatter _message = new("{Message:lj}", CultureInfo.InvariantCulture);

    public void Emit(LogEvent logEvent)
    {
        var suffix = logEvent.Exception is { } ex ? $" ({ex.GetType().Name}: {ex.Message})" : string.Empty;
        log.AddLine(Render(_line, logEvent) + suffix);

        if (logEvent.Level >= LogEventLevel.Warning)
        {
            log.AddProblem(new RecentProblem(logEvent.Timestamp, logEvent.Level.ToString(), Render(_message, logEvent) + suffix));
        }
    }

    private static string Render(MessageTemplateTextFormatter formatter, LogEvent logEvent)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        formatter.Format(logEvent, writer);
        return writer.ToString();
    }
}
