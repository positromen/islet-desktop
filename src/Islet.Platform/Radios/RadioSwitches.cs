using System.Runtime.InteropServices;
using Islet.Core.Controls;
using RadioAccessStatus = Windows.Devices.Radios.RadioAccessStatus;
using RadioKind = Islet.Core.Controls.RadioKind;
using RadioState = Windows.Devices.Radios.RadioState;
using WinRadio = Windows.Devices.Radios.Radio;
using WinRadioKind = Windows.Devices.Radios.RadioKind;

namespace Islet.Platform.Radios;

/// <summary>
/// CTL-01/02 spike: Wi-Fi and Bluetooth through Windows.Devices.Radios. An unpackaged app may be
/// refused (RequestAccessAsync), and some adapters report no software control; then the button
/// opens the Windows settings page and says why.
/// </summary>
public static class RadioSwitches
{
    public static async Task<IReadOnlyList<RadioInfo>> ReadAsync()
    {
        var result = new List<RadioInfo>();
        RadioAccessStatus access;
        IReadOnlyList<WinRadio> radios;
        try
        {
            access = await WinRadio.RequestAccessAsync();
            radios = await WinRadio.GetRadiosAsync();
        }
        catch (COMException)
        {
            return [Missing(RadioKind.WiFi, "Windows didn't answer about the radios."), Missing(RadioKind.Bluetooth, "Windows didn't answer about the radios.")];
        }

        foreach (var kind in new[] { RadioKind.WiFi, RadioKind.Bluetooth })
        {
            var radio = radios.FirstOrDefault(r => r.Kind == (kind == RadioKind.WiFi ? WinRadioKind.WiFi : WinRadioKind.Bluetooth));
            if (radio is null)
            {
                result.Add(Missing(kind, kind == RadioKind.WiFi ? "No Wi-Fi adapter." : "No Bluetooth adapter."));
                continue;
            }

            var on = radio.State == RadioState.On;
            var reason = access != RadioAccessStatus.Allowed ? "Windows doesn't let Islet switch radios. Open settings to change it."
                : radio.State == RadioState.Disabled ? "The adapter is turned off in Device Manager or by a hardware switch."
                : null;
            result.Add(new RadioInfo(kind, Present: true, on, CanToggle: reason is null, reason));
        }

        return result;
    }

    /// <summary>Turns a radio on or off; false if Windows refused (the caller opens settings).</summary>
    public static async Task<bool> SetAsync(RadioKind kind, bool on)
    {
        try
        {
            if (await WinRadio.RequestAccessAsync() != RadioAccessStatus.Allowed)
            {
                return false;
            }

            var radio = (await WinRadio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == (kind == RadioKind.WiFi ? WinRadioKind.WiFi : WinRadioKind.Bluetooth));
            return radio is not null && await radio.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed;
        }
        catch (COMException)
        {
            return false;
        }
    }

    private static RadioInfo Missing(RadioKind kind, string reason) => new(kind, Present: false, On: false, CanToggle: false, reason);
}
