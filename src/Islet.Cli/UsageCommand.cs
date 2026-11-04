using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Islet.Core.Agents;
using Islet.Core.Ipc;

namespace Islet.Cli;

/// <summary>
/// <c>isletctl usage</c>: piped Claude Code's status line JSON, it sends Islet only the usage
/// numbers (limits, context tokens, model name) for the island's ring. A status line runs after
/// every reply, so this never prints, never fails and gives up fast.
/// </summary>
internal static class UsageCommand
{
    private const int ConnectMs = 50;

    public static async Task RunAsync()
    {
        try
        {
            using var stdin = Console.OpenStandardInput();
            using var reader = new StreamReader(stdin, Encoding.UTF8);
            var json = await reader.ReadToEndAsync();
            if (json.Length == 0 || !File.Exists($@"\\.\pipe\{IpcProtocol.PipeName}") || IpcToken.Load(IpcToken.DefaultPath) is not { } token)
            {
                return;
            }

            if (ClaudeUsage.FromStatusLine(json, DateTimeOffset.UtcNow) is not { } usage)
            {
                return;
            }

            await using var pipe = new NamedPipeClientStream(".", IpcProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(ConnectMs);
            using var cts = new CancellationTokenSource(1_000);
            var payload = JsonSerializer.Serialize(usage, ClaudeUsageJsonContext.Default.ClaudeUsage);
            await IpcProtocol.WriteAsync(pipe, new IpcRequest(token, ClaudeUsage.Kind, "claude", payload, false, 1_000, []), cts.Token);
            await IpcProtocol.ReadResponseAsync(pipe, cts.Token);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or OperationCanceledException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            // Islet closed or busy: the status line must never stall on it.
        }
    }
}
