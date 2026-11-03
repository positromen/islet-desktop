using Islet.Core;
using Islet.Core.Startup;
using Microsoft.Win32;

namespace Islet.Platform.Startup;

/// <summary>HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Islet. Per user, no elevation.</summary>
public sealed class RunKeyStartupRegistration : IStartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = Branding.AppName;

    public string? ReadCommand()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
        return key?.GetValue(ValueName) as string;
    }

    public void Write(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true)
            ?? throw new InvalidOperationException($"Couldn't open HKCU\\{RunKey}.");
        key.SetValue(ValueName, command, RegistryValueKind.String);
    }

    public void Remove()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
