using System.IO.Pipes;
using Islet.Core.Ipc;
using Microsoft.Extensions.Logging;

namespace Islet.Platform.Ipc;

/// <summary>
/// ADR-002 / PLT-03: the local pipe isletctl talks to. CurrentUserOnly restricts it to this Windows
/// user (and makes clients verify the server's owner); every request must carry the install token.
/// Each connection is handled on the pool; a decision request may wait for the owner's choice.
/// </summary>
public sealed class PipeServer(ILogger<PipeServer> logger) : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;
    private string _token = string.Empty;
    private Func<IpcRequest, CancellationToken, Task<IpcResponse>>? _handler;

    public string PipeName { get; private set; } = IpcProtocol.PipeName;

    public bool IsRunning => _loop is { IsCompleted: false };

    public void Start(string token, Func<IpcRequest, CancellationToken, Task<IpcResponse>> handler, string? pipeName = null)
    {
        _token = token;
        _handler = handler;
        PipeName = pipeName ?? IpcProtocol.PipeName;
        _loop = Task.Run(() => AcceptLoopAsync(_stop.Token));
        logger.LogInformation("Agent pipe listening");
    }

    /// <summary>
    /// Synchronous and bounded on purpose: the host disposes on the UI thread, so an async dispose
    /// that resumes there would deadlock.
    /// </summary>
    public void Dispose()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        _stop.Cancel();
        try
        {
            _loop?.Wait(TimeSpan.FromMilliseconds(500));
        }
        catch (AggregateException ex) when (ex.InnerExceptions.All(e => e is OperationCanceledException))
        {
            // The accept loop ends by cancellation.
        }
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var server = new NamedPipeServerStream(
                PipeName,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await server.WaitForConnectionAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                await server.DisposeAsync();
                throw;
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Pipe accept failed");
                await server.DisposeAsync();
                continue;
            }

            _ = Task.Run(() => HandleAsync(server, cancellationToken), cancellationToken);
        }
    }

    private async Task HandleAsync(NamedPipeServerStream server, CancellationToken cancellationToken)
    {
        await using (server)
        {
            try
            {
                var request = await IpcProtocol.ReadRequestAsync(server, cancellationToken);
                if (request is null)
                {
                    return;
                }

                IpcResponse response;
                if (!IpcProtocol.TokensMatch(request.Token, _token))
                {
                    logger.LogWarning("Pipe request with a wrong token refused");
                    response = new IpcResponse(false, null, "unauthorized");
                }
                else
                {
                    // The client's disconnect cancels a pending decision (Claude Code timed out or was closed).
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    response = await _handler!(request, linked.Token);
                }

                await IpcProtocol.WriteAsync(server, response, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                logger.LogDebug(ex, "Pipe client gone or sent bad data");
            }
            catch (OperationCanceledException)
            {
                // Shutting down.
            }
        }
    }
}
