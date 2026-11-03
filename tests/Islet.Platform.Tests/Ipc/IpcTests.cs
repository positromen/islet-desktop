using System.IO.Pipes;
using Islet.Core.Ipc;
using Islet.Platform.Ipc;
using Islet.Platform.Secrets;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Platform.Tests.Ipc;

public sealed class PipeServerTests : IAsyncDisposable
{
    private readonly string _pipe = $"Islet-test-{Guid.NewGuid():N}";
    private readonly PipeServer _server = new(NullLogger<PipeServer>.Instance);

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    private async Task<IpcResponse?> SendAsync(string token, string payload)
    {
        await using var client = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(2000, TestContext.Current.CancellationToken);
        await IpcProtocol.WriteAsync(client, new IpcRequest(token, IpcProtocol.HookKind, "claude", payload, false, 0, []), TestContext.Current.CancellationToken);
        return await IpcProtocol.ReadResponseAsync(client, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_request_with_the_right_token_reaches_the_handler()
    {
        _server.Start("secret-token", (request, _) => Task.FromResult(new IpcResponse(true, "echo:" + request.Payload, null)), _pipe);

        var response = await SendAsync("secret-token", "{\"hook_event_name\":\"Stop\"}");

        response.ShouldNotBeNull().Ok.ShouldBeTrue();
        response.Stdout.ShouldBe("echo:{\"hook_event_name\":\"Stop\"}");
    }

    [Fact]
    public async Task A_wrong_token_is_refused_without_calling_the_handler()
    {
        var called = false;
        _server.Start("secret-token", (_, _) =>
        {
            called = true;
            return Task.FromResult(IpcResponse.NoDecision);
        }, _pipe);

        var response = await SendAsync("guess", "{}");

        response.ShouldNotBeNull().Ok.ShouldBeFalse();
        response.Error.ShouldBe("unauthorized");
        called.ShouldBeFalse();
    }

    [Fact]
    public async Task Several_clients_can_be_served_at_once()
    {
        var gate = new TaskCompletionSource();
        _server.Start("t", async (request, _) =>
        {
            if (request.Payload == "slow")
            {
                await gate.Task;
            }

            return new IpcResponse(true, request.Payload, null);
        }, _pipe);

        var slow = SendAsync("t", "slow");
        var fast = await SendAsync("t", "fast");
        fast!.Stdout.ShouldBe("fast");
        gate.SetResult();
        (await slow)!.Stdout.ShouldBe("slow");
    }
}

public class IpcTokenTests
{
    [Fact]
    public void Token_is_created_once_and_protected_on_disk()
    {
        var path = Path.Combine(Path.GetTempPath(), "islet-tests", Guid.NewGuid().ToString("N"), "ipc.token");
        try
        {
            var first = IpcToken.LoadOrCreate(path);
            var second = IpcToken.LoadOrCreate(path);

            second.ShouldBe(first);
            IpcToken.Load(path).ShouldBe(first);
            System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).ShouldNotContain(first);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void A_missing_token_file_reads_as_null() =>
        IpcToken.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).ShouldBeNull();
}

public class CredentialStoreTests
{
    [Fact]
    public void Secrets_round_trip_and_delete()
    {
        var store = new CredentialStore();
        var name = $"test-{Guid.NewGuid():N}";
        try
        {
            store.Get(name).ShouldBeNull();
            store.Set(name, "sk-test-1234 ünïcode");

            store.Get(name).ShouldBe("sk-test-1234 ünïcode");
            store.Delete(name).ShouldBeTrue();
            store.Get(name).ShouldBeNull();
            store.Delete(name).ShouldBeFalse();
        }
        finally
        {
            store.Delete(name);
        }
    }
}
