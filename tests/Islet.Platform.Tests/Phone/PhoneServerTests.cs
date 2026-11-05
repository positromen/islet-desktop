using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using Islet.Core.Phone;
using Islet.Platform.Phone;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Platform.Tests.Phone;

public sealed class PhoneServerTests : IAsyncLifetime
{
    private readonly string _folder = Directory.CreateTempSubdirectory("islet-phone-").FullName;
    private readonly Events _events = new();
    private X509Certificate2 _certificate = null!;
    private string _fingerprint = null!;

    private string Inbox => Path.Combine(_folder, "inbox");

    public ValueTask InitializeAsync()
    {
        _certificate = LocalCertificate.LoadOrCreate(Path.Combine(_folder, "phone.cert"));
        _fingerprint = LocalCertificate.Fingerprint(_certificate);
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _certificate.Dispose();
        Directory.Delete(_folder, recursive: true);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Without_the_link_token_nothing_is_served()
    {
        var session = new TransferSession(TransferDirection.Receive, TimeProvider.System);
        await using var server = await Start(session);
        using var http = Client(server);
        (await http.GetAsync(new Uri($"https://127.0.0.1:{server.Port}/"), Cancel)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await http.GetAsync(new Uri($"https://127.0.0.1:{server.Port}/?t=guess"), Cancel)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var page = await http.GetAsync(server.Link, Cancel);
        page.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await page.Content.ReadAsStringAsync(Cancel)).ShouldContain("6-digit PIN");
        page.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task Five_wrong_pins_lock_the_session_over_the_network()
    {
        var session = new TransferSession(TransferDirection.Receive, TimeProvider.System);
        await using var server = await Start(session);
        using var http = Client(server, session.Token);
        var wrong = session.Pin == "000000" ? "111111" : "000000";
        for (var left = 4; left >= 1; left--)
        {
            var reply = await http.PostAsJsonAsync("/api/pin", new { pin = wrong }, Cancel);
            reply.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await reply.Content.ReadFromJsonAsync<PinRefusal>(Cancel))!.TriesLeft.ShouldBe(left);
        }

        (await http.PostAsJsonAsync("/api/pin", new { pin = wrong }, Cancel)).StatusCode.ShouldBe((HttpStatusCode)423);
        (await http.PostAsJsonAsync("/api/pin", new { pin = session.Pin }, Cancel)).StatusCode.ShouldBe((HttpStatusCode)423);
        (await http.GetAsync(server.Link, Cancel)).StatusCode.ShouldBe((HttpStatusCode)423);
    }

    [Fact]
    public async Task An_upload_lands_in_the_inbox_under_a_safe_name_and_never_outside_it()
    {
        var session = new TransferSession(TransferDirection.Receive, TimeProvider.System);
        await using var server = await Start(session);
        using var http = Client(server, session.Token);

        // Without the PIN's key: refused.
        (await Upload(http, "x.txt", "no")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        await Unlock(http, session);
        var reply = await Upload(http, @"..\..\evil.txt", "hello from the phone");
        reply.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await reply.Content.ReadFromJsonAsync<UploadResponse>(Cancel))!.Saved.ShouldBe("evil.txt");
        File.ReadAllText(Path.Combine(Inbox, "evil.txt")).ShouldBe("hello from the phone");
        File.Exists(Path.Combine(_folder, "evil.txt")).ShouldBeFalse();
        Directory.GetFiles(Inbox, "*.part").ShouldBeEmpty();

        (await Upload(http, "evil.txt", "again")).StatusCode.ShouldBe(HttpStatusCode.OK);
        File.ReadAllText(Path.Combine(Inbox, "evil (2).txt")).ShouldBe("again");
        _events.Saved.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Oversize_uploads_are_refused_before_anything_is_written()
    {
        var session = new TransferSession(TransferDirection.Receive, TimeProvider.System, new TransferLimits(MaxFileBytes: 1000, MaxSessionBytes: 1500));
        await using var server = await Start(session);
        using var http = Client(server, session.Token);
        await Unlock(http, session);
        (await Upload(http, "big.bin", new string('x', 2000))).StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        (await Upload(http, "a.bin", new string('x', 900))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Upload(http, "b.bin", new string('x', 900))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        Directory.GetFiles(Inbox).Select(Path.GetFileName).ShouldBe(["a.bin"]);
    }

    [Fact]
    public async Task A_send_session_lists_and_serves_only_the_offered_files()
    {
        var offeredPath = Path.Combine(_folder, "holiday.jpg");
        File.WriteAllBytes(offeredPath, [1, 2, 3, 4, 5]);
        var session = new TransferSession(TransferDirection.Send, TimeProvider.System);
        await using var server = await Start(session, [new OfferedFile("f1", offeredPath, "holiday.jpg", 5)]);
        using var http = Client(server, session.Token);
        (await http.GetAsync("/api/files", Cancel)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var key = await Unlock(http, session);

        var files = await http.GetFromJsonAsync<FileEntry[]>("/api/files", Cancel);
        files!.Single().Name.ShouldBe("holiday.jpg");
        (await http.GetByteArrayAsync("/api/download/f1", Cancel)).ShouldBe(new byte[] { 1, 2, 3, 4, 5 });
        (await http.GetAsync("/api/download/..%2F..%2Fwin.ini", Cancel)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // The page's download links carry the token and key in the query instead of headers.
        using var plain = Client(server);
        (await plain.GetAsync($"/api/download/f1?t={session.Token}&k={key}", Cancel)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Upload(http, "x.txt", "no")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_closed_session_answers_gone_and_a_stopped_one_not_at_all()
    {
        var session = new TransferSession(TransferDirection.Receive, TimeProvider.System);
        var server = await Start(session);
        using var http = Client(server, session.Token);
        session.Close();
        (await http.GetAsync(server.Link, Cancel)).StatusCode.ShouldBe(HttpStatusCode.Gone);
        var link = server.Link;
        await server.DisposeAsync();
        await Should.ThrowAsync<HttpRequestException>(() => http.GetAsync(link, Cancel));
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private Task<PhoneServer> Start(TransferSession session, IReadOnlyList<OfferedFile>? offered = null) =>
        PhoneServer.StartAsync(IPAddress.Loopback, 0, _certificate, session, Inbox, offered ?? [], _events, NullLogger.Instance);

    // Like LocalSend: trust exactly this certificate, by fingerprint.
    private HttpClient Client(PhoneServer server, string? token = null)
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate is not null && LocalCertificate.Fingerprint(certificate) == _fingerprint,
        };
        var http = new HttpClient(handler) { BaseAddress = new Uri($"https://127.0.0.1:{server.Port}") };
        if (token is not null)
        {
            http.DefaultRequestHeaders.Add("X-Islet-Token", token);
        }

        return http;
    }

    private static async Task<string> Unlock(HttpClient http, TransferSession session)
    {
        var reply = await http.PostAsJsonAsync("/api/pin", new { pin = session.Pin }, Cancel);
        reply.StatusCode.ShouldBe(HttpStatusCode.OK);
        var key = (await reply.Content.ReadFromJsonAsync<PinResponse>(Cancel))!.Key;
        http.DefaultRequestHeaders.Add("X-Islet-Key", key);
        return key;
    }

    private static Task<HttpResponseMessage> Upload(HttpClient http, string name, string text)
    {
        var content = new StringContent(text);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return http.PostAsync($"/api/upload?name={Uri.EscapeDataString(name)}", content, Cancel);
    }

    private sealed class Events : IPhoneServerEvents
    {
        public List<string> Saved { get; } = [];

        public void Uploading(string name, long done, long total)
        {
        }

        public void Received(string path, long bytes) => Saved.Add(path);

        public void Downloaded(string name, long bytes)
        {
        }

        public void PinRejected(int triesLeft)
        {
        }
    }
}
