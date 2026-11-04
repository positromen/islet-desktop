using System.IO;
using System.Net.Http;
using Islet.Core;
using Islet.Core.Tools;
using Microsoft.Extensions.Logging;

namespace Islet.App.Tools;

/// <summary>
/// TLS-15: ECB reference rates from Frankfurter (no key), fetched only when a currency is converted
/// and the cached ones are over 12 hours old. Offline, the last rates are used and their date shown.
/// </summary>
public sealed class CurrencyService(IsletPaths paths, TimeProvider time, ILogger<CurrencyService> logger) : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private CurrencyRates? _rates;
    private DateTimeOffset _fetched;

    private string CacheFile => Path.Combine(Path.GetDirectoryName(paths.Database)!, "currency-rates.json");

    public async Task<CurrencyRates?> RatesAsync()
    {
        if (_rates is null && File.Exists(CacheFile))
        {
            _rates = CurrencyRates.Parse(await File.ReadAllTextAsync(CacheFile));
            _fetched = File.GetLastWriteTimeUtc(CacheFile);
        }

        if (_rates is not null && time.GetUtcNow() - _fetched < CurrencyRates.FreshFor)
        {
            return _rates;
        }

        try
        {
            if (_http.DefaultRequestHeaders.UserAgent.Count == 0)
            {
                _http.DefaultRequestHeaders.UserAgent.ParseAdd("Islet/0.1 (Windows desktop companion; currency)");
            }

            var json = await _http.GetStringAsync(new Uri(CurrencyRates.Address));
            if (CurrencyRates.Parse(json) is { } fresh)
            {
                _rates = fresh;
                _fetched = time.GetUtcNow();
                await File.WriteAllTextAsync(CacheFile, fresh.ToJson());
                logger.LogInformation("Currency rates of {Date} fetched ({Count} currencies)", fresh.Date, fresh.Rates.Count);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            logger.LogInformation("Currency rates unreachable; using {Date}", _rates?.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "none");
        }

        return _rates;
    }

    public void Dispose() => _http.Dispose();
}
