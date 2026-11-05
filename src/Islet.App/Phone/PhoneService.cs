using System.IO;
using System.Windows.Threading;
using Islet.App.Motion;
using Islet.Core;
using Islet.Core.Activities;
using Islet.Core.Phone;
using Islet.Platform.Phone;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Islet.App.Phone;

/// <summary>A file received in this session (shown in the Phone window).</summary>
public sealed record ReceivedFile(string Path, long Bytes);

/// <summary>
/// PHN-01 to 06: one phone session at a time, started by the owner. Checks the network first
/// (a private LAN address on a network Windows marks Private), then runs the HTTPS server until
/// Stop, ten minutes or a lockout. Progress shows in the island. Logs counts and sizes only.
/// Calls run on the UI thread; server callbacks are marshalled to it.
/// </summary>
public sealed class PhoneService(IsletPaths paths, IActivityEngine activities, TimeProvider time, ILogger<PhoneService> logger) : IPhoneServerEvents, IAsyncDisposable
{
    public const string ActivityId = "phone.session";

    private readonly List<ReceivedFile> _received = [];
    private PhoneServer? _server;
    private DispatcherTimer? _timer;
    private int _downloads;

    /// <summary>Raised on the UI thread whenever anything about the session changes.</summary>
    public event EventHandler? Changed;

    public TransferSession? Session { get; private set; }

    public PhoneServer? Server => _server;

    public string? Fingerprint { get; private set; }

    /// <summary>Why the last start failed (no home network, a Public network, the port refused).</summary>
    public string? Problem { get; private set; }

    /// <summary>"photo.jpg 45%" while an upload runs, else null.</summary>
    public string? Progress { get; private set; }

    public IReadOnlyList<ReceivedFile> Received => _received;

    public int Downloads => _downloads;

    public static string Inbox => Path.Combine(DownloadsFolder(), "Islet");

    public bool Running => _server is not null && Session is { IsOpen: true };

    public async Task<bool> StartAsync(TransferDirection direction, IReadOnlyList<OfferedFile> offered)
    {
        await StopAsync();
        Problem = null;
        _received.Clear();
        _downloads = 0;
        var lan = LanAddress.Find();
        if (lan is null)
        {
            return Fail("This PC isn't on a home network (Wi-Fi or Ethernet). Connect, then try again.");
        }

        if (!lan.PrivateCategory)
        {
            return Fail("Windows marks this network as Public, so Islet won't open to it. If it's your home network, set it to Private in Settings → Network & internet.");
        }

        try
        {
            var certificate = LocalCertificate.LoadOrCreate(Path.Combine(paths.Root, "phone.cert"));
            Fingerprint = LocalCertificate.Fingerprint(certificate);
            Session = new TransferSession(direction, time);
            _server = await PhoneServer.StartAsync(lan.Address, 0, certificate, Session, Inbox, offered, this, logger);
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or InvalidOperationException)
        {
            logger.LogWarning("Phone session didn't start ({Error})", ex.GetType().Name);
            Session = null;
            return Fail("The phone link couldn't start on this network.");
        }

        _timer ??= UiTimers.Create(TimeSpan.FromSeconds(1), (_, _) => Tick(), System.Windows.Application.Current.Dispatcher);
        UiTimers.Start(_timer);
        logger.LogInformation("Phone session started ({Direction}, {Count} file(s) offered)", direction, offered.Count);
        Announce();
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public async Task StopAsync()
    {
        if (_timer is not null)
        {
            UiTimers.Stop(_timer);
        }

        if (_server is { } server)
        {
            _server = null;
            await server.DisposeAsync();
            logger.LogInformation("Phone session ended: {Received} file(s) received ({Bytes:0.0} MB), {Downloads} download(s)", _received.Count, _received.Sum(r => r.Bytes) / 1048576.0, _downloads);
        }

        Progress = null;
        activities.Dismiss(ActivityId);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    void IPhoneServerEvents.Uploading(string name, long done, long total) => OnUi(() =>
    {
        Progress = total > 0 ? $"{name} {done * 100 / total}%" : name;
        Announce();
        Changed?.Invoke(this, EventArgs.Empty);
    });

    void IPhoneServerEvents.Received(string path, long bytes) => OnUi(() =>
    {
        _received.Add(new ReceivedFile(path, bytes));
        Progress = null;
        activities.Post(new ActivityRequest(ActivityId + ".received", "phone", ActivityPriority.Normal, "Received from phone", Path.GetFileName(path), "", Duration: TimeSpan.FromSeconds(5)));
        Announce();
        Changed?.Invoke(this, EventArgs.Empty);
    });

    void IPhoneServerEvents.Downloaded(string name, long bytes) => OnUi(() =>
    {
        _downloads++;
        Changed?.Invoke(this, EventArgs.Empty);
    });

    void IPhoneServerEvents.PinRejected(int triesLeft) => OnUi(() =>
    {
        logger.LogInformation("Phone session: a wrong PIN ({Left} tries left)", triesLeft);
        Changed?.Invoke(this, EventArgs.Empty);
    });

    // Downloads can be moved; Windows keeps where in the user's shell folders.
    private static string DownloadsFolder()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders");
        return key?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string is { Length: > 0 } folder && Directory.Exists(folder)
            ? folder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    private static void OnUi(Action action) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(action);

    private bool Fail(string problem)
    {
        Problem = problem;
        Changed?.Invoke(this, EventArgs.Empty);
        return false;
    }

    private void Tick()
    {
        if (Session is { IsOpen: false })
        {
            _ = StopAsync();
            return;
        }

        Announce();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Announce()
    {
        if (Session is not { } session)
        {
            return;
        }

        var left = session.Remaining;
        var text = Progress ?? (session.Direction == TransferDirection.Receive ? "Phone can send" : "Phone can download");
        activities.Post(new ActivityRequest(ActivityId, "phone", ActivityPriority.Ambient, text, $"{(int)left.TotalMinutes}:{left.Seconds:00}", "", CoalesceKey: ActivityId, AmbientRank: AmbientRanks.Countdown - 4));
    }
}
