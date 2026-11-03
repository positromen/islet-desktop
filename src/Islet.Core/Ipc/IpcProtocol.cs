using System.Buffers.Binary;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islet.Core.Ipc;

// Shared with isletctl (NativeAOT) by source link: BCL only, no reflection, source-generated JSON.

/// <summary>One process in the hook's parent chain (AGT-15): id, start time (against PID reuse) and name.</summary>
public sealed record AncestorProcess(int Pid, long StartTicks, string Name);

/// <summary>What isletctl sends. <see cref="Payload"/> is the hook's stdin JSON, unchanged.</summary>
public sealed record IpcRequest(
    string Token,
    string Kind,
    string Agent,
    string Payload,
    bool WantsDecision,
    int TimeoutMs,
    IReadOnlyList<AncestorProcess> Ancestry);

/// <summary>Islet's answer. <see cref="Stdout"/> is printed verbatim by isletctl (empty = no decision).</summary>
public sealed record IpcResponse(bool Ok, string? Stdout, string? Error)
{
    public static IpcResponse NoDecision { get; } = new(true, null, null);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(IpcRequest))]
[JsonSerializable(typeof(IpcResponse))]
public sealed partial class IpcJsonContext : JsonSerializerContext;

/// <summary>Pipe name, framing (4-byte little-endian length + UTF-8 JSON) and limits.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class IpcProtocol
{
    public const int MaxMessageBytes = 1024 * 1024;
    public const string HookKind = "hook";

    /// <summary>One pipe per Windows user; the pipe itself is CurrentUserOnly.</summary>
    public static string PipeName => $"Islet-{WindowsIdentity.GetCurrent().User?.Value ?? "user"}";

    public static async Task WriteAsync(Stream stream, IpcRequest message, CancellationToken cancellationToken) =>
        await WriteFrameAsync(stream, JsonSerializer.SerializeToUtf8Bytes(message, IpcJsonContext.Default.IpcRequest), cancellationToken);

    public static async Task WriteAsync(Stream stream, IpcResponse message, CancellationToken cancellationToken) =>
        await WriteFrameAsync(stream, JsonSerializer.SerializeToUtf8Bytes(message, IpcJsonContext.Default.IpcResponse), cancellationToken);

    public static async Task<IpcRequest?> ReadRequestAsync(Stream stream, CancellationToken cancellationToken) =>
        await ReadFrameAsync(stream, cancellationToken) is { } bytes ? JsonSerializer.Deserialize(bytes, IpcJsonContext.Default.IpcRequest) : null;

    public static async Task<IpcResponse?> ReadResponseAsync(Stream stream, CancellationToken cancellationToken) =>
        await ReadFrameAsync(stream, cancellationToken) is { } bytes ? JsonSerializer.Deserialize(bytes, IpcJsonContext.Default.IpcResponse) : null;

    /// <summary>Constant-time comparison so the token can't be guessed byte by byte.</summary>
    public static bool TokensMatch(string? a, string? b)
    {
        if (a is null || b is null)
        {
            return false;
        }

        var x = Encoding.UTF8.GetBytes(a);
        var y = Encoding.UTF8.GetBytes(b);
        return x.Length == y.Length && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(x, y);
    }

    private static async Task WriteFrameAsync(Stream stream, byte[] body, CancellationToken cancellationToken)
    {
        if (body.Length > MaxMessageBytes)
        {
            throw new InvalidDataException("Message too large.");
        }

        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(body, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    private static async Task<byte[]?> ReadFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[4];
        if (!await ReadExactlyAsync(stream, header, cancellationToken))
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is < 0 or > MaxMessageBytes)
        {
            throw new InvalidDataException("Bad message length.");
        }

        var body = new byte[length];
        return await ReadExactlyAsync(stream, body, cancellationToken) ? body : null;
    }

    private static async Task<bool> ReadExactlyAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken);
            if (n == 0)
            {
                return false;
            }

            read += n;
        }

        return true;
    }
}
