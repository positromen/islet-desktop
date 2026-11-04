using System.Text.Json;
using System.Windows;
using Islet.Core.Agents;
using Islet.Core.Ipc;
using Microsoft.Extensions.Logging;

namespace Islet.App.Agents;

/// <summary>
/// The latest Claude usage from <c>isletctl usage</c> (the owner's status line pipes it in after each
/// reply): the island's ring and the limits in Agents mode read it. Memory only; nothing is stored.
/// </summary>
public sealed class ClaudeUsageService(TimeProvider time, ILogger<ClaudeUsageService> logger)
{
    private ClaudeUsage? _latest;

    /// <summary>Raised on the UI thread when new numbers arrive.</summary>
    public event EventHandler? Changed;

    /// <summary>The latest usage with expired windows dropped, or null before the first report.</summary>
    public ClaudeUsage? Current => _latest?.Current(time.GetUtcNow());

    public IpcResponse Handle(IpcRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ClaudeUsage? usage;
        try
        {
            usage = JsonSerializer.Deserialize(request.Payload, ClaudeUsageJsonContext.Default.ClaudeUsage);
        }
        catch (JsonException)
        {
            return new IpcResponse(false, null, "unreadable usage");
        }

        if (usage is null)
        {
            return new IpcResponse(false, null, "unreadable usage");
        }

        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            var changed = _latest is null || _latest with { At = usage.At } != usage;
            _latest = usage;
            if (changed)
            {
                logger.LogDebug("Claude usage: 5-hour {FiveHour}%, weekly {Week}%", usage.FiveHour?.UsedPercent, usage.SevenDay?.UsedPercent);
                Changed?.Invoke(this, EventArgs.Empty);
            }
        });
        return new IpcResponse(true, null, null);
    }

    /// <summary>Developer menu: pretends the status line reported this.</summary>
    public void Fake(ClaudeUsage usage) => Handle(new IpcRequest(string.Empty, ClaudeUsage.Kind, "claude", JsonSerializer.Serialize(usage, ClaudeUsageJsonContext.Default.ClaudeUsage), false, 0, []));
}
