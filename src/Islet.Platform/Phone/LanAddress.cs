using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Islet.Core.Phone;

namespace Islet.Platform.Phone;

/// <summary>The address a phone session listens on, and whether Windows trusts that network.</summary>
public sealed record LanInfo(IPAddress Address, string Adapter, bool PrivateCategory);

/// <summary>
/// PHN-04/06: finds this PC's home-network address (a private IPv4 on an adapter that's up and
/// has a gateway) and asks Windows whether that network is marked Private. Sessions refuse to
/// start on a Public network such as café Wi-Fi.
/// </summary>
public static class LanAddress
{
    /// <summary>The best private LAN address, or null when the PC isn't on a home network.</summary>
    public static LanInfo? Find()
    {
        var candidates = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                && !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
                && !n.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase))
            .Select(n => (Interface: n, Properties: n.GetIPProperties()))
            .SelectMany(x => x.Properties.UnicastAddresses
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && LanRules.IsPrivateLan(a.Address))
                .Select(a => (x.Interface, x.Properties, a.Address)))
            .OrderByDescending(x => x.Properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
            .ThenBy(x => x.Interface.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 0 : 1)
            .ToList();
        if (candidates.Count == 0)
        {
            return null;
        }

        var best = candidates[0];
        var index = best.Properties.GetIPv4Properties()?.Index;
        return new LanInfo(best.Address, best.Interface.Name, index is { } i && IsPrivateCategory(i));
    }

    // MSFT_NetConnectionProfile: NetworkCategory 0 = Public, 1 = Private, 2 = DomainAuthenticated.
    private static bool IsPrivateCategory(int interfaceIndex)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\StandardCimv2", $"SELECT NetworkCategory FROM MSFT_NetConnectionProfile WHERE InterfaceIndex = {interfaceIndex}");
            foreach (var profile in searcher.Get())
            {
                using (profile)
                {
                    if (Convert.ToInt32(profile["NetworkCategory"], System.Globalization.CultureInfo.InvariantCulture) is 1 or 2)
                    {
                        return true;
                    }
                }
            }
        }
        catch (ManagementException)
        {
            // Unknown counts as not private.
        }

        return false;
    }
}
