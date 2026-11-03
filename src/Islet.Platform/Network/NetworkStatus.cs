using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.NetworkManagement.WiFi;
using Islet.Core.Controls;
using Windows.Networking.Connectivity;

namespace Islet.Platform.Network;

/// <summary>
/// CTL-11/CTL-01: the internet connection (NetworkInformation, event-driven) with the Wi-Fi name,
/// signal bars and band (the band from Native WiFi's channel number). Standard user.
/// </summary>
public static class NetworkStatus
{
    /// <summary>Raised on a WinRT thread when connectivity changes.</summary>
    public static event EventHandler? Changed
    {
        add => NetworkInformation.NetworkStatusChanged += _ => value?.Invoke(null, EventArgs.Empty);
        remove { /* NetworkInformation keeps the handler for the process lifetime; Islet subscribes once. */ }
    }

    public static NetworkState Current()
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile is null)
            {
                return NetworkState.Offline;
            }

            var level = profile.GetNetworkConnectivityLevel() switch
            {
                NetworkConnectivityLevel.InternetAccess => NetworkLevel.Online,
                NetworkConnectivityLevel.None => NetworkLevel.Offline,
                _ => NetworkLevel.Limited,
            };
            var wifi = profile.IsWlanConnectionProfile;
            var name = wifi ? profile.WlanConnectionProfileDetails?.GetConnectedSsid() : profile.ProfileName;
            int? bars = wifi ? profile.GetSignalBars() is { } b ? b : null : null;
            return new NetworkState(level, string.IsNullOrEmpty(name) ? profile.ProfileName : name, wifi, bars, wifi ? Connectivity.BandFor(WifiChannel(), null) : null);
        }
        catch (COMException)
        {
            return NetworkState.Offline;
        }
    }

    /// <summary>The channel of the first connected Wi-Fi interface, or null.</summary>
    private static unsafe uint? WifiChannel()
    {
        uint negotiated;
        HANDLE handle;
        if (PInvoke.WlanOpenHandle(2, null, &negotiated, &handle) != 0)
        {
            return null;
        }

        try
        {
            WLAN_INTERFACE_INFO_LIST* list;
            if (PInvoke.WlanEnumInterfaces(handle, null, &list) != 0)
            {
                return null;
            }

            try
            {
                var interfaces = list->InterfaceInfo.AsSpan((int)list->dwNumberOfItems);
                foreach (var item in interfaces)
                {
                    var guid = item.InterfaceGuid;
                    uint size;
                    void* data;
                    if (PInvoke.WlanQueryInterface(handle, &guid, WLAN_INTF_OPCODE.wlan_intf_opcode_channel_number, null, &size, &data, null) != 0 || data is null)
                    {
                        continue;
                    }

                    var channel = size >= sizeof(uint) ? *(uint*)data : 0u;
                    PInvoke.WlanFreeMemory(data);
                    if (channel > 0)
                    {
                        return channel;
                    }
                }
            }
            finally
            {
                PInvoke.WlanFreeMemory(list);
            }
        }
        finally
        {
            _ = PInvoke.WlanCloseHandle(handle, null);
        }

        return null;
    }
}
