using System.Text.Json;
using System.Windows;
using Islet.Core.Agents;
using Islet.Core.Ipc;
using Microsoft.Extensions.Logging;

namespace Islet.App.Agents;

/// <summary>
/// The latest Claude usage for the island's ring and Agents mode's limits. Two sources: the
/// account (<see cref="ClaudeAccountUsage"/>, the same numbers as Claude's Account &amp; Usage
/// panel) and, when Claude Code runs in a terminal, its status line through <c>isletctl usage</c>
/// (which adds the context tokens). The account's limits win. Memory only; nothing is stored.
/// </summary>
public sealed class ClaudeUsageService(TimeProvider time, ILogger<ClaudeUsageService> logger)
{
    private ClaudeUsage? _account;
    private ClaudeUsage? _statusLine;

    /// <summary>Raised on the UI thread when the numbers change.</summary>
    public event EventHandler? Changed;

    /// <summary>The usage to show (expired windows dropped), or null when there is none.</summary>
    public ClaudeUsage? Current
    {
        get
        {
            var now = time.GetUtcNow();
            if (_account is { } account)
            {
                return (_statusLine is { } line ? account with { ContextTokens = line.ContextTokens, ContextSize = line.ContextSize, ContextPercent = line.ContextPercent, Model = line.Model } : account).Current(now);
            }

            return _statusLine?.Current(now);
        }
    }

    /// <summary>The account's numbers (any thread).</summary>
    public void Report(ClaudeUsage account) => OnUi(() =>
    {
        var changed = _account is null || _account with { At = account.At } != account;
        _account = account;
        if (changed)
        {
            logger.LogDebug("Claude usage (account): 5-hour {FiveHour}%, weekly {Week}%", account.FiveHour?.UsedPercent, account.SevenDay?.UsedPercent);
        }

        // Every report, so the tooltip's "resets in" stays current.
        Changed?.Invoke(this, EventArgs.Empty);
    });

    /// <summary>The account couldn't be read: its numbers stop showing (any thread).</summary>
    public void ClearAccount() => OnUi(() =>
    {
        if (_account is not null)
        {
            _account = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    });

    /// <summary><c>isletctl usage</c>: a status line's numbers.</summary>
    public IpcResponse Handle(IpcRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ClaudeUsage? line;
        try
        {
            line = JsonSerializer.Deserialize(request.Payload, ClaudeUsageJsonContext.Default.ClaudeUsage);
        }
        catch (JsonException)
        {
            return new IpcResponse(false, null, "unreadable usage");
        }

        if (line is null)
        {
            return new IpcResponse(false, null, "unreadable usage");
        }

        OnUi(() =>
        {
            var changed = _statusLine is null || _statusLine with { At = line.At } != line;
            _statusLine = line;
            if (changed)
            {
                logger.LogDebug("Claude usage (status line): 5-hour {FiveHour}%, weekly {Week}%", line.FiveHour?.UsedPercent, line.SevenDay?.UsedPercent);
                Changed?.Invoke(this, EventArgs.Empty);
            }
        });
        return new IpcResponse(true, null, null);
    }

    private static void OnUi(Action action) => Application.Current?.Dispatcher.BeginInvoke(action);
}
