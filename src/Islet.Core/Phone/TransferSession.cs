using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Islet.Core.Phone;

public enum TransferDirection
{
    /// <summary>The phone sends files to the PC.</summary>
    Receive,

    /// <summary>The PC offers files for the phone to download (or pushes them to LocalSend).</summary>
    Send,
}

public enum PinCheck
{
    Ok,
    Wrong,
    Locked,
    Closed,
}

/// <summary>
/// PHN-04/05: one sharing session the owner opened. The QR link carries a one-time token; the PC
/// shows a fresh 6-digit PIN; five wrong PINs lock the session; it takes no new requests after
/// 10 minutes or once closed. A correct PIN grants an access key (a cookie) so the page doesn't
/// ask again. Secrets are compared in constant time and never logged.
/// </summary>
public sealed class TransferSession
{
    public const int MaxPinAttempts = 5;

    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly TimeProvider _time;
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private long _reserved;
    private bool _closed;

    public TransferSession(TransferDirection direction, TimeProvider time, TransferLimits? limits = null)
    {
        _time = time ?? throw new ArgumentNullException(nameof(time));
        Direction = direction;
        Limits = limits ?? TransferLimits.Default;
        Token = NewSecret(24);
        Pin = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        Started = time.GetUtcNow();
        Expires = Started + Lifetime;
    }

    public TransferDirection Direction { get; }

    public TransferLimits Limits { get; }

    /// <summary>The one-time token in the QR link (URL-safe).</summary>
    public string Token { get; }

    /// <summary>The 6-digit PIN shown on the PC.</summary>
    public string Pin { get; }

    public DateTimeOffset Started { get; }

    public DateTimeOffset Expires { get; }

    public int WrongPins { get; private set; }

    public bool Locked => WrongPins >= MaxPinAttempts;

    /// <summary>Bytes accepted so far (reserved when an upload starts).</summary>
    public long Reserved => Interlocked.Read(ref _reserved);

    /// <summary>Open for new requests: not closed, not locked, not expired.</summary>
    public bool IsOpen => !_closed && !Locked && _time.GetUtcNow() < Expires;

    public TimeSpan Remaining => IsOpen ? Expires - _time.GetUtcNow() : TimeSpan.Zero;

    public void Close() => _closed = true;

    public bool TokenMatches(string? token) => IsOpen && Same(token, Token);

    /// <summary>Checks a PIN; the fifth wrong one locks the session for good.</summary>
    public PinCheck CheckPin(string? pin)
    {
        lock (_gate)
        {
            if (Locked)
            {
                return PinCheck.Locked;
            }

            if (!IsOpen)
            {
                return PinCheck.Closed;
            }

            if (Same(pin?.Trim(), Pin))
            {
                return PinCheck.Ok;
            }

            WrongPins++;
            return Locked ? PinCheck.Locked : PinCheck.Wrong;
        }
    }

    /// <summary>After a correct PIN: a key the page sends back instead of the PIN.</summary>
    public string GrantAccess()
    {
        var key = NewSecret(24);
        lock (_gate)
        {
            _keys.Add(key);
        }

        return key;
    }

    public bool HasAccess(string? key)
    {
        if (!IsOpen || key is null)
        {
            return false;
        }

        lock (_gate)
        {
            // Constant time per candidate; the set holds a handful of keys.
            var found = false;
            foreach (var granted in _keys)
            {
                found |= Same(key, granted);
            }

            return found;
        }
    }

    /// <summary>Reserves room for a file before it's received; null when it fits, else why not.</summary>
    public string? Reserve(long bytes)
    {
        if (bytes < 0)
        {
            return "The size is missing.";
        }

        if (bytes > Limits.MaxFileBytes)
        {
            return $"Files over {TransferLimits.Describe(Limits.MaxFileBytes)} aren't accepted.";
        }

        lock (_gate)
        {
            if (_reserved + bytes > Limits.MaxSessionBytes)
            {
                return $"This session takes up to {TransferLimits.Describe(Limits.MaxSessionBytes)} in all.";
            }

            _reserved += bytes;
            return null;
        }
    }

    /// <summary>Gives back room that a cancelled or failed file had reserved.</summary>
    public void Release(long bytes)
    {
        lock (_gate)
        {
            _reserved = Math.Max(0, _reserved - bytes);
        }
    }

    private static string NewSecret(int bytes) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool Same(string? given, string expected) =>
        given is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected));
}

/// <summary>PHN-06 size limits: per file and per session.</summary>
public sealed record TransferLimits(long MaxFileBytes, long MaxSessionBytes)
{
    public static TransferLimits Default { get; } = new(10L * 1024 * 1024 * 1024, 20L * 1024 * 1024 * 1024);

    public static string Describe(long bytes) => bytes >= 1024L * 1024 * 1024
        ? string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024 * 1024):0.#} GB")
        : string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024):0.#} MB");
}
