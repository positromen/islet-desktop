using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.Core.Clipboard;
using Microsoft.Extensions.Logging;

namespace Islet.App.ClipHistory;

/// <summary>A fetched preview and its picture (null when the page has none or it didn't load).</summary>
public sealed record ShownPreview(LinkPreview Preview, ImageSource? Image);

/// <summary>
/// TLS-26: link previews, fetched only when the owner hovers a link in the history. No cookies, a
/// 3 s timeout, at most 1 MB per page or picture, and every connection checks the address it
/// resolved to, so a public name pointing at the router or this PC is refused. Previews live in
/// memory for the session only. Links are never logged.
/// </summary>
public sealed class LinkPreviewService : IDisposable
{
    private const int CacheSize = 200;

    private readonly HttpClient _http;
    private readonly ILogger<LinkPreviewService> _logger;
    private readonly Dictionary<string, ShownPreview?> _cache = new(StringComparer.Ordinal);
    private readonly Queue<string> _order = new();
    private readonly Dictionary<string, Task<ShownPreview?>> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _why = new(StringComparer.Ordinal);

    public LinkPreviewService(ILogger<LinkPreviewService> logger)
    {
        _logger = logger;
        var handler = new SocketsHttpHandler
        {
            UseCookies = false,
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 3,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = LinkPreviews.Timeout,
            ConnectCallback = ConnectPublicAsync,
        };
        _http = new HttpClient(handler) { Timeout = LinkPreviews.Timeout };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36");
        _http.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
    }

    /// <summary>Why a link has no preview, in a few words (after a fetch that found none).</summary>
    public string? Why(string link) => _why.GetValueOrDefault(link);

    /// <summary>A preview already fetched this session, if any (no network).</summary>
    public bool TryCached(string link, out ShownPreview? preview) => _cache.TryGetValue(link, out preview);

    /// <summary>Fetches (once per link per session) the page's preview; null when it can't or mustn't.</summary>
    public Task<ShownPreview?> GetAsync(string link)
    {
        if (_cache.TryGetValue(link, out var cached))
        {
            return Task.FromResult(cached);
        }

        if (_pending.TryGetValue(link, out var running))
        {
            return running;
        }

        var task = FetchAsync(link);
        _pending[link] = task;
        return task;
    }

    public void Dispose() => _http.Dispose();

    // Resolves the host and connects only to a public address: DNS can't sneak past MayFetch.
    private static async ValueTask<Stream> ConnectPublicAsync(SocketsHttpConnectionContext context, CancellationToken cancel)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancel);
        var target = addresses.FirstOrDefault(LinkPreviews.IsPublic)
            ?? throw new HttpRequestException("The link resolves only to a local address.");
        if (addresses.Any(a => !LinkPreviews.IsPublic(a)))
        {
            throw new HttpRequestException("The link resolves to a local address.");
        }

        var socket = new Socket(target.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(target, context.DnsEndPoint.Port), cancel);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private async Task<ShownPreview?> FetchAsync(string link)
    {
        var watch = Stopwatch.StartNew();
        ShownPreview? result = null;
        var answered = true;
        try
        {
            if (!Uri.TryCreate(link, UriKind.Absolute, out var page) || !LinkPreviews.MayFetch(page))
            {
                _logger.LogDebug("Link preview: not fetched (not a public web address)");
                _why[link] = "not a public web page";
                return null;
            }

            using var response = await _http.GetAsync(page, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType is not ("text/html" or "application/xhtml+xml"))
            {
                _logger.LogDebug("Link preview: no page to read ({Status})", (int)response.StatusCode);
                _why[link] = response.StatusCode switch
                {
                    HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => "the site didn't allow it",
                    HttpStatusCode.NotFound or HttpStatusCode.Gone => "the page wasn't found",
                    _ when !response.IsSuccessStatusCode => "the site didn't answer",
                    _ => "not a web page",
                };
                return null;
            }

            var bytes = await ReadCappedAsync(response);
            var charset = response.Content.Headers.ContentType?.CharSet?.Trim('"');
            var encoding = charset is not null && TryEncoding(charset) is { } named ? named : Encoding.UTF8;
            var preview = LinkPreviews.Parse(encoding.GetString(bytes), response.RequestMessage?.RequestUri ?? page);
            if (preview.IsEmpty)
            {
                _why[link] = "the page has no title";
                return null;
            }

            result = new ShownPreview(preview, preview.Image is { } image ? await PictureAsync(image) : null);
            _logger.LogDebug("Link preview: fetched in {Ms} ms (picture {Picture})", watch.ElapsedMilliseconds, result.Image is not null);
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or SocketException or NotSupportedException)
        {
            // A timeout or network error isn't an answer: the next hover tries again.
            answered = false;
            _logger.LogDebug("Link preview: not fetched ({Error})", ex.GetType().Name);
            _why[link] = ex is TaskCanceledException ? "the site took too long" : "offline or unreachable";
            return null;
        }
        finally
        {
            _pending.Remove(link);
            if (answered)
            {
                Remember(link, result);
            }
        }
    }

    private async Task<ImageSource?> PictureAsync(Uri image)
    {
        try
        {
            using var response = await _http.GetAsync(image, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.Ordinal) != true)
            {
                return null;
            }

            var bytes = await ReadCappedAsync(response);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 96;
            bitmap.StreamSource = new MemoryStream(bytes);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or NotSupportedException or FileFormatException or SocketException)
        {
            return null;
        }
    }

    private static async Task<byte[]> ReadCappedAsync(HttpResponseMessage response)
    {
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var memory = new MemoryStream();
        var buffer = new byte[16384];
        int read;
        while (memory.Length < LinkPreviews.MaxBytes && (read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, LinkPreviews.MaxBytes - memory.Length)))) > 0)
        {
            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }

    private static Encoding? TryEncoding(string name)
    {
        try
        {
            return Encoding.GetEncoding(name);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private void Remember(string link, ShownPreview? preview)
    {
        if (!_cache.ContainsKey(link))
        {
            _order.Enqueue(link);
            if (_order.Count > CacheSize)
            {
                _cache.Remove(_order.Dequeue());
            }
        }

        _cache[link] = preview;
    }
}
