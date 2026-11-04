using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Windows.Threading;
using Islet.App.Motion;
using Islet.Core.Agents;
using Microsoft.Extensions.Logging;

namespace Islet.App.Agents;

/// <summary>
/// The owner's choice: the same 5-hour and weekly numbers as Claude's Account &amp; Usage panel, from
/// the account's usage address, every 5 minutes. It reads Claude Code's sign-in token from
/// .credentials.json for each request and keeps it only for that request: never logged, never
/// stored, sent nowhere but api.anthropic.com. It never refreshes the token (that would sign
/// Claude Code out); an expired one just waits for Claude Code to renew it. The address is not
/// documented, so any failure only hides the ring.
/// </summary>
public sealed class ClaudeAccountUsage(ClaudeUsageService usage, TimeProvider time, ILogger<ClaudeAccountUsage> logger) : IDisposable
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(5);
    private static readonly Uri Address = new("https://api.anthropic.com/api/oauth/usage");

    // Its own client: no logging handler ever sees the Authorization header.
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private DispatcherTimer? _timer;
    private string? _lastProblem;
    private bool _busy;

    public void Start()
    {
        _timer = UiTimers.Create(Every, (_, _) => _ = RefreshAsync(), System.Windows.Application.Current.Dispatcher);
        UiTimers.Start(_timer);
        _ = RefreshAsync();
    }

    public void Dispose()
    {
        if (_timer is not null)
        {
            UiTimers.Stop(_timer);
        }

        _http.Dispose();
    }

    /// <summary>Asks once now (also the developer menu's "Claude usage: refresh").</summary>
    public async Task RefreshAsync()
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        try
        {
            if (ReadToken() is not { } token)
            {
                return;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, Address);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("anthropic-beta", "oauth-2025-04-20");
            request.Headers.UserAgent.ParseAdd("Islet/0.1 (Windows desktop companion; usage ring)");
            using var response = await _http.SendAsync(request).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Problem(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    ? "Claude's sign-in wasn't accepted (Claude Code renews it when it next runs)"
                    : $"Claude usage answered {(int)response.StatusCode}");
                return;
            }

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (ClaudeUsage.FromAccountUsage(json, time.GetUtcNow()) is not { } account)
            {
                Problem("Claude usage came back without limits (a plan without them, or the address changed)");
                return;
            }

            _lastProblem = null;
            usage.Report(account);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            Problem("Claude usage unreachable (offline?)");
        }
        finally
        {
            _busy = false;
        }
    }

    // Claude Code's sign-in: %USERPROFILE%\.claude\.credentials.json (or CLAUDE_CONFIG_DIR), claudeAiOauth.
    private string? ReadToken()
    {
        var dir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        var file = Path.Combine(dir, ".credentials.json");
        if (!File.Exists(file))
        {
            Problem("Claude Code isn't signed in on this PC");
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (!doc.RootElement.TryGetProperty("claudeAiOauth", out var oauth)
                || !oauth.TryGetProperty("accessToken", out var token) || token.ValueKind != JsonValueKind.String)
            {
                Problem("Claude Code's sign-in has no account token (an API key login has no plan limits)");
                return null;
            }

            if (oauth.TryGetProperty("expiresAt", out var expires) && expires.ValueKind == JsonValueKind.Number
                && DateTimeOffset.FromUnixTimeMilliseconds(expires.GetInt64()) <= time.GetUtcNow())
            {
                Problem("Claude's sign-in has expired; Claude Code renews it when it next runs");
                return null;
            }

            return token.GetString();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Problem("Claude Code's sign-in file couldn't be read");
            return null;
        }
    }

    // Each kind of problem is logged once (no token, no response body), and the ring hides.
    private void Problem(string what)
    {
        usage.ClearAccount();
        if (what != _lastProblem)
        {
            _lastProblem = what;
            logger.LogInformation("Usage ring: {Problem}", what);
        }
    }
}
