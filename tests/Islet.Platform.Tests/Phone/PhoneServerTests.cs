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

    [Fact]
    public async Task After_ten_minutes_the_link_and_the_key_stop_working()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow);
        var session = new TransferSession(TransferDirection.Receive, clock);
        await using var server = await Start(session);
        using var http = Client(server, session.Token);
        await Unlock(http, session);
        clock.Advance(TransferSession.Lifetime);
        (await http.GetAsync(server.Link, Cancel)).StatusCode.ShouldBe(HttpStatusCode.Gone);
        (await Upload(http, "late.txt", "late")).StatusCode.ShouldBe(HttpStatusCode.Gone);
        Directory.Exists(Inbox).ShouldBeFalse();
    }

    [Fact]
    public async Task An_upload_without_a_declared_size_is_refused()
    {
        var session = new TransferSession(TransferDirection.Receive, TimeProvider.System);
        await using var server = await Start(session);
        using var http = Client(server, session.Token);
        await Unlock(http, session);
        using var body = new StreamContent(new UnknownLength(new byte[100]));
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        (await http.PostAsync("/api/upload?name=x.bin", body, Cancel)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (Directory.Exists(Inbox) ? Directory.GetFiles(Inbox) : []).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_one_gigabyte_file_arrives_whole()
    {
        if (Environment.GetEnvironmentVariable("ISLET_LONG_TESTS") != "1")
        {
            Assert.Skip("Set ISLET_LONG_TESTS=1 to send 1 GB over loopback.");
        }

        const long size = 1024L * 1024 * 1024;
        var session = new TransferSession(TransferDirection.Receive, TimeProvider.System);
        await using var server = await Start(session);
        using var http = Client(server, session.Token);
        http.Timeout = TimeSpan.FromMinutes(5);
        await Unlock(http, session);
        using var body = new StreamContent(new Pattern(size), 1 << 20);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        body.Headers.ContentLength = size;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        (await http.PostAsync("/api/upload?name=video.mp4", body, Cancel)).StatusCode.ShouldBe(HttpStatusCode.OK);
        watch.Stop();
        new FileInfo(Path.Combine(Inbox, "video.mp4")).Length.ShouldBe(size);
        TestContext.Current.SendDiagnosticMessage($"1 GB in {watch.Elapsed.TotalSeconds:0.0} s ({size / 1048576.0 / watch.Elapsed.TotalSeconds:0} MB/s)");
        File.WriteAllText(Path.Combine(_folder, "speed.txt"), $"{watch.Elapsed.TotalSeconds:0.0}");
        Console.WriteLine($"PHONE-1GB {watch.Elapsed.TotalSeconds:0.0} s, {size / 1048576.0 / watch.Elapsed.TotalSeconds:0} MB/s");
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // A stream that won't say how long it is, so HttpClient sends it chunked (no Content-Length).
    private sealed class UnknownLength(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    // 1 GB of bytes made on the fly, so the test needs no 1 GB buffer.
    private sealed class Pattern(long length) : Stream
    {
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position { get => _position; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = (int)Math.Min(count, length - _position);
            for (var i = 0; i < n; i++)
            {
                buffer[offset + i] = (byte)((_position + i) * 31);
            }

            _position += n;
            return n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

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
