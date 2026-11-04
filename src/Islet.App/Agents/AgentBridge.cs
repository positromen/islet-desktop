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
/// <c>isletctl notify</c> messages (ACT-11) go to the notify bridge; <c>isletctl usage</c> to the usage service.
/// </summary>
public sealed class AgentBridge(PipeServer pipe, BridgeInstaller installer, IAgentEventSink sink, Notifications.NotifyBridge notify, ClaudeUsageService usage, ILogger<AgentBridge> logger) : IDisposable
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
        if (request.Kind == Islet.Core.Notifications.NotifyCommand.Kind)
        {
            return notify.Handle(request);
        }

        if (request.Kind == Islet.Core.Agents.ClaudeUsage.Kind)
        {
            return usage.Handle(request);
        }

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
