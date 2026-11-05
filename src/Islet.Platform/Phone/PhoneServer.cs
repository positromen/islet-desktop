using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Serialization;
using Islet.Core.Phone;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Islet.Platform.Phone;

/// <summary>A file the PC offers for download in a Send session.</summary>
public sealed record OfferedFile(string Id, string Path, string Name, long Size);

/// <summary>What the server tells the App as a session runs (names are for the owner's window, never the log).</summary>
public interface IPhoneServerEvents
{
    void Uploading(string name, long done, long total);

    void Received(string path, long bytes);

    void Downloaded(string name, long bytes);

    void PinRejected(int triesLeft);
}

/// <summary>
/// PHN-02/03/04: the HTTPS server for one browser session. It listens only while the session is
/// open, on the given LAN address, and answers only home-network peers that carry the session's
/// link token; after the PIN, every call needs the access key. Uploads stream to a .part file in
/// the inbox and are renamed when complete; the declared size is enforced both ways.
/// </summary>
public sealed class PhoneServer : IAsyncDisposable
{
    private const string TokenHeader = "X-Islet-Token";
    private const string KeyHeader = "X-Islet-Key";

    private readonly WebApplication _app;
    private readonly TransferSession _session;
    private readonly string _inbox;
    private readonly IReadOnlyList<OfferedFile> _offered;
    private readonly IPhoneServerEvents _events;
    private readonly ILogger _logger;
    private readonly byte[] _page;

    private PhoneServer(WebApplication app, TransferSession session, string inbox, IReadOnlyList<OfferedFile> offered, IPhoneServerEvents events, ILogger logger, byte[] page)
    {
        _app = app;
        _session = session;
        _inbox = inbox;
        _offered = offered;
        _events = events;
        _logger = logger;
        _page = page;
    }

    /// <summary>The link for the QR code: https://address:port/?t=token.</summary>
    public Uri Link { get; private set; } = null!;

    public int Port { get; private set; }

    public static async Task<PhoneServer> StartAsync(IPAddress address, int port, X509Certificate2 certificate, TransferSession session, string inbox, IReadOnlyList<OfferedFile> offered, IPhoneServerEvents events, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(session);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            // A little above the file limit, so the session's own check answers (413) instead of a cut connection.
            kestrel.Limits.MaxRequestBodySize = session.Limits.MaxFileBytes + (64 * 1024);
            kestrel.Listen(address, port, listen =>
            {
                listen.Protocols = HttpProtocols.Http1AndHttp2;
                listen.UseHttps(certificate);
            });
        });
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, PhoneJsonContext.Default));
        var app = builder.Build();
        await using var page = typeof(PhoneServer).Assembly.GetManifestResourceStream("Islet.Platform.Phone.phone.html")
            ?? throw new InvalidOperationException("The phone page isn't embedded.");
        using var copy = new MemoryStream();
        await page.CopyToAsync(copy);
        var server = new PhoneServer(app, session, inbox, offered, events, logger, copy.ToArray());
        server.Map();
        await app.StartAsync();
        var bound = app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        server.Port = new Uri(bound).Port;
        server.Link = new Uri($"https://{(address.Equals(IPAddress.Any) ? IPAddress.Loopback : address)}:{server.Port}/?t={session.Token}");
        logger.LogInformation("Phone session: listening ({Direction})", session.Direction);
        return server;
    }

    public async ValueTask DisposeAsync()
    {
        _session.Close();
        using (var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2)))
        {
            await _app.StopAsync(stop.Token);
        }

        await _app.DisposeAsync();
        _logger.LogInformation("Phone session: stopped");
    }

    private void Map()
    {
        // Every request: a home-network peer, an open session, and this session's link token.
        _app.Use(async (context, next) =>
        {
            if (!LanRules.MayConnect(context.Connection.RemoteIpAddress))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            if (!_session.IsOpen)
            {
                context.Response.StatusCode = _session.Locked ? StatusCodes.Status423Locked : StatusCodes.Status410Gone;
                await context.Response.WriteAsync(_session.Locked ? "This session is locked after too many wrong PINs." : "This link has expired. Start a new session on the PC.");
                return;
            }

            var token = context.Request.Headers[TokenHeader].FirstOrDefault() ?? context.Request.Query["t"].FirstOrDefault();
            if (!_session.TokenMatches(token))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            await next(context);
        });

        _app.MapGet("/", () => Results.Bytes(_page, "text/html; charset=utf-8"));

        _app.MapPost("/api/pin", (PinRequest request) =>
        {
            var check = _session.CheckPin(request.Pin);
            switch (check)
            {
                case PinCheck.Ok:
                    return Results.Json(new PinResponse(_session.GrantAccess(), _session.Direction == TransferDirection.Receive ? "receive" : "send", (long)_session.Remaining.TotalSeconds, _session.Limits.MaxFileBytes), PhoneJsonContext.Default.PinResponse);
                case PinCheck.Wrong:
                    var left = TransferSession.MaxPinAttempts - _session.WrongPins;
                    _events.PinRejected(left);
                    return Results.Json(new PinRefusal(left), PhoneJsonContext.Default.PinRefusal, statusCode: StatusCodes.Status401Unauthorized);
                default:
                    _events.PinRejected(0);
                    return Results.StatusCode(StatusCodes.Status423Locked);
            }
        });

        _app.MapGet("/api/files", (HttpContext context) =>
            !Allowed(context) ? Results.Unauthorized()
            : Results.Json(_offered.Select(f => new FileEntry(f.Id, f.Name, f.Size)).ToArray(), PhoneJsonContext.Default.FileEntryArray));

        _app.MapGet("/api/download/{id}", (HttpContext context, string id) =>
        {
            if (!Allowed(context) || _session.Direction != TransferDirection.Send)
            {
                return Results.Unauthorized();
            }

            var file = _offered.FirstOrDefault(f => f.Id == id);
            if (file is null || !File.Exists(file.Path))
            {
                return Results.NotFound();
            }

            context.Response.OnCompleted(() =>
            {
                _events.Downloaded(file.Name, file.Size);
                return Task.CompletedTask;
            });
            return Results.File(file.Path, "application/octet-stream", file.Name, enableRangeProcessing: true);
        });

        _app.MapPost("/api/upload", (HttpContext context, string? name) => ReceiveAsync(context, name));
    }

    private bool Allowed(HttpContext context) =>
        _session.HasAccess(context.Request.Headers[KeyHeader].FirstOrDefault() ?? context.Request.Query["k"].FirstOrDefault());

    private async Task<IResult> ReceiveAsync(HttpContext context, string? sentName)
    {
        if (!Allowed(context) || _session.Direction != TransferDirection.Receive)
        {
            return Results.Unauthorized();
        }

        var declared = context.Request.ContentLength ?? -1;
        if (_session.Reserve(declared) is { } problem)
        {
            return Results.Text(problem, statusCode: declared > _session.Limits.MaxFileBytes ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status400BadRequest);
        }

        Directory.CreateDirectory(_inbox);
        var target = SafeNames.FreePath(_inbox, sentName);
        if (!SafeNames.IsInside(_inbox, target))
        {
            _session.Release(declared);
            return Results.BadRequest();
        }

        var name = Path.GetFileName(target);
        var part = target + ".part";
        long written = 0;
        var complete = false;
        try
        {
            await using (var file = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = new byte[1 << 16];
                var lastReport = 0L;
                int read;
                while ((read = await context.Request.Body.ReadAsync(buffer, context.RequestAborted)) > 0)
                {
                    written += read;
                    if (written > declared)
                    {
                        return Results.Text("More data than the declared size.", statusCode: StatusCodes.Status400BadRequest);
                    }

                    await file.WriteAsync(buffer.AsMemory(0, read), context.RequestAborted);
                    if (written - lastReport >= 1 << 20 || written == declared)
                    {
                        lastReport = written;
                        _events.Uploading(name, written, declared);
                    }
                }
            }

            if (written != declared)
            {
                return Results.Text("The upload stopped early.", statusCode: StatusCodes.Status400BadRequest);
            }

            File.Move(part, target);
            complete = true;
            _events.Received(target, written);
            return Results.Json(new UploadResponse(name), PhoneJsonContext.Default.UploadResponse);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or Microsoft.AspNetCore.Http.BadHttpRequestException)
        {
            return Results.StatusCode(StatusCodes.Status400BadRequest);
        }
        finally
        {
            if (!complete)
            {
                _session.Release(declared);
                if (File.Exists(part))
                {
                    File.Delete(part);
                }
            }
        }
    }
}

public sealed record PinRequest(string? Pin);

public sealed record PinResponse(string Key, string Direction, long SecondsLeft, long MaxFileBytes);

public sealed record PinRefusal(int TriesLeft);

public sealed record FileEntry(string Id, string Name, long Size);

public sealed record UploadResponse(string Saved);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PinRequest))]
[JsonSerializable(typeof(PinResponse))]
[JsonSerializable(typeof(PinRefusal))]
[JsonSerializable(typeof(FileEntry[]))]
[JsonSerializable(typeof(UploadResponse))]
public sealed partial class PhoneJsonContext : JsonSerializerContext;
