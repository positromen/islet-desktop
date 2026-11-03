using System.Globalization;
using Microsoft.Win32;

namespace Islet.Platform.Windows;

public sealed record OsInfo(string ProductName, string DisplayVersion, int Build, int Revision)
{
    public const int Windows11Build22H2 = 22621;
    public const int Windows10Build2004 = 19041;

    public string BuildText => string.Create(CultureInfo.InvariantCulture, $"{Build}.{Revision}");

    public override string ToString() => $"{ProductName} {DisplayVersion} (build {BuildText})";

    /// <summary>Reads the OS name and build from the registry; ProductName still says "Windows 10" on 11, so it's corrected.</summary>
    public static OsInfo Current()
    {
        var version = Environment.OSVersion.Version;
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var product = key?.GetValue("ProductName") as string ?? "Windows";
        var display = key?.GetValue("DisplayVersion") as string ?? string.Empty;
        var revision = key?.GetValue("UBR") is int ubr ? ubr : 0;
        if (version.Build >= 22000)
        {
            product = product.Replace("Windows 10", "Windows 11", StringComparison.Ordinal);
        }

        return new OsInfo(product, display, version.Build, revision);
    }
}
