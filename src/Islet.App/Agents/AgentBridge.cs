using Islet.Core.Ipc;
using Islet.Platform.Ipc;
using Microsoft.Extensions.Logging;

namespace Islet.App.Agents;

/// <summary>Receives hook events from isletctl and hands them to whoever handles agents.</summary>
public interface IAgentEventSink
{
    /// <summary>Returns the stdout isletctl should print (null = no decision).</summary>
    Task<string?> HandleAsync(IpcRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// ADR-003: owns the pipe isletctl connects to. Non-decision events are acknowledged at once so the
/// hook adds ≤50 ms; decision events wait for the sink (the owner's choice or a timeout).
/// </summary>
public sealed class AgentBridge(PipeServer pipe, BridgeInstaller installer, IAgentEventSink sink, ILogger<AgentBridge> logger) : IDisposable
{
    public void Start()
    {
        installer.EnsureInstalled();
        var token = IpcToken.LoadOrCreate(IpcToken.DefaultPath);
        pipe.Start(token, HandleAsync);
    }

    public void Dispose() => pipe.Dispose();

    private async Task<IpcResponse> HandleAsync(IpcRequest request, CancellationToken cancellationToken)
    {
        if (request.Kind != IpcProtocol.HookKind)
        {
            return new IpcResponse(false, null, "unknown request");
        }

        if (!request.WantsDecision)
        {
            // Fire and forget: the agent never waits on Islet's processing.
            _ = Task.Run(async () =>
            {
                try
                {
                    await sink.HandleAsync(request, CancellationToken.None);
                }
                catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException)
                {
                    logger.LogWarning(ex, "Agent event couldn't be processed");
                }
            }, CancellationToken.None);
            return IpcResponse.NoDecision;
        }

        try
        {
            return new IpcResponse(true, await sink.HandleAsync(request, cancellationToken), null);
        }
        catch (OperationCanceledException)
        {
            return IpcResponse.NoDecision;
        }
        catch (System.Text.Json.JsonException ex)
        {
            logger.LogWarning(ex, "Agent decision request couldn't be read");
            return IpcResponse.NoDecision;
        }
    }
}

/// <summary>Task 2 placeholder: logs event names only (never prompts, commands or file contents).</summary>
public sealed class LoggingAgentSink(ILogger<LoggingAgentSink> logger) : IAgentEventSink
{
    public Task<string?> HandleAsync(IpcRequest request, CancellationToken cancellationToken)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(request.Payload);
        var root = doc.RootElement;
        var name = root.TryGetProperty("hook_event_name", out var n) ? n.GetString() : "?";
        var tool = root.TryGetProperty("tool_name", out var t) ? t.GetString() : null;
        logger.LogInformation("Agent event {Agent} {Event} {Tool} (decision: {Decision}, {Depth} ancestors)", request.Agent, name, tool, request.WantsDecision, request.Ancestry.Count);
        return Task.FromResult<string?>(null);
    }
}
