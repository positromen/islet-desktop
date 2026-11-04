using System.Net;
using System.Net.Http.Headers;

namespace Islet.Core.Calendar;

/// <summary>What a fetch found: new text, no change since last time, or a failure to name.</summary>
public sealed record FeedFetch(FeedFetchResult Result, string? Ics = null, string? ETag = null, DateTimeOffset? LastModified = null, string? Problem = null);

public enum FeedFetchResult
{
    Updated,
    NotModified,
    Failed,
}

/// <summary>
/// CAL-02: downloads one ICS feed politely: conditional requests with the last ETag and
/// Last-Modified, a 5 MB cap and a 20 s timeout. Problems are reported by kind, never with the
/// address in them, because the address is a secret.
/// </summary>
public sealed class FeedFetcher(HttpClient http)
{
    public const int MaxBytes = 5 * 1024 * 1024;
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public async Task<FeedFetch> FetchAsync(Uri url, string? etag, DateTimeOffset? lastModified, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/calendar"));
        if (etag is not null && EntityTagHeaderValue.TryParse(etag, out var tag))
        {
            request.Headers.IfNoneMatch.Add(tag);
        }

        if (lastModified is { } since)
        {
            request.Headers.IfModifiedSince = since;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                return new FeedFetch(FeedFetchResult.NotModified);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new FeedFetch(FeedFetchResult.Failed, Problem: response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    ? "The calendar address no longer works. Copy a fresh secret address from the calendar's settings."
                    : $"The calendar server answered {(int)response.StatusCode}.");
            }

            if (response.Content.Headers.ContentLength > MaxBytes)
            {
                return new FeedFetch(FeedFetchResult.Failed, Problem: "The calendar is larger than 5 MB.");
            }

            var text = await ReadCappedAsync(response.Content, timeout.Token).ConfigureAwait(false);
            if (text is null)
            {
                return new FeedFetch(FeedFetchResult.Failed, Problem: "The calendar is larger than 5 MB.");
            }

            if (!text.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
            {
                return new FeedFetch(FeedFetchResult.Failed, Problem: "That address doesn't return a calendar (no iCalendar data).");
            }

            return new FeedFetch(FeedFetchResult.Updated, text, response.Headers.ETag?.ToString(), response.Content.Headers.LastModified);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new FeedFetch(FeedFetchResult.Failed, Problem: "The calendar server didn't answer in 20 seconds.");
        }
        catch (HttpRequestException ex)
        {
            return new FeedFetch(FeedFetchResult.Failed, Problem: ex.HttpRequestError switch
            {
                HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError => "Couldn't reach the calendar server.",
                HttpRequestError.SecureConnectionError => "The calendar server's secure connection failed.",
                _ => "The calendar couldn't be downloaded.",
            });
        }
    }

    private static async Task<string?> ReadCappedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }
}
