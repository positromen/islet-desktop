using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Islet.Core.Phone;

/// <summary>Where a phone session may listen, and who may talk to it (PHN-06: private-network peers only).</summary>
public static class LanRules
{
    /// <summary>A home-network IPv4 address: 10/8, 172.16/12 or 192.168/16.</summary>
    public static bool IsPrivateLan(IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }

    /// <summary>A peer may connect if it's on the same private network (or this PC itself, for tests).</summary>
    public static bool MayConnect(IPAddress? peer) =>
        peer is not null && (IPAddress.IsLoopback(peer) || IsPrivateLan(peer));

    /// <summary>"AB:CD:EF:…" — the first <paramref name="pairs"/> bytes of a hex fingerprint, for reading aloud.</summary>
    public static string Readable(string hexFingerprint, int pairs = 8)
    {
        ArgumentNullException.ThrowIfNull(hexFingerprint);
        var hex = hexFingerprint.ToUpper(CultureInfo.InvariantCulture);
        return string.Join(':', Enumerable.Range(0, Math.Min(pairs, hex.Length / 2)).Select(i => hex.Substring(i * 2, 2)));
    }
}
