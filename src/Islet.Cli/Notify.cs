using System.IO.Pipes;
using System.Text.Json;
using Islet.Core.Ipc;
using Islet.Core.Notifications;

namespace Islet.Cli;

/// <summary>
/// ACT-11: <c>isletctl notify</c>. Bad arguments print the usage and exit 2. When Islet isn't
/// running it exits 0 without a word, so scripts never fail because of it. A refusal from Islet
/// (wrong token, unknown template) is printed and exits 1.
/// </summary>
internal static class Notify
{
    private const int ConnectMs = 200;

    public static async Task<int> RunAsync(string[] args)
    {
        var (message, error) = NotifyCommand.Parse(args);
        if (message is null)
        {
            await Console.Error.WriteLineAsync(error);
            await Console.Error.WriteLineAsync(NotifyCommand.Usage);
            return 2;
        }

        if (!File.Exists($@"\\.\pipe\{IpcProtocol.PipeName}") || IpcToken.Load(IpcToken.DefaultPath) is not { } token)
        {
            return 0;
        }

        try
        {
            await using var pipe = new NamedPipeClientStream(".", IpcProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(ConnectMs);
            using var cts = new CancellationTokenSource(2_000);
            var payload = JsonSerializer.Serialize(message, NotifyJsonContext.Default.NotifyMessage);
            await IpcProtocol.WriteAsync(pipe, new IpcRequest(token, NotifyCommand.Kind, "script", payload, false, 2_000, Ancestry.Current()), cts.Token);
            var response = await IpcProtocol.ReadResponseAsync(pipe, cts.Token);
            if (response is { Ok: false, Error: { } refusal })
            {
                await Console.Error.WriteLineAsync(refusal);
                return 1;
            }

            return 0;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or OperationCanceledException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            // Islet closed or busy: a notification isn't worth failing a script over.
            return 0;
        }
    }
}
