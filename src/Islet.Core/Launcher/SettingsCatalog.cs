using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islet.Core.Launcher;

/// <summary>One Settings page in the catalog: its title, its ms-settings: URI and the words that find it.</summary>
public sealed record SettingsPage(string Name, string Uri, string[] Keywords);

/// <summary>
/// TLS-25: a curated catalog of Windows 11 Settings pages (settings-catalog.json, embedded), searched
/// with the apps. Opening a page is just its ms-settings: URI; nothing is read from Settings itself.
/// </summary>
public static class SettingsCatalog
{
    private static readonly Lazy<IReadOnlyList<AppEntry>> Entries = new(Load);

    public static IReadOnlyList<AppEntry> All => Entries.Value;

    private static IReadOnlyList<AppEntry> Load()
    {
        using var stream = typeof(SettingsCatalog).Assembly.GetManifestResourceStream("Islet.Core.Launcher.settings-catalog.json")
            ?? throw new InvalidOperationException("The Settings catalog isn't embedded.");
        var pages = JsonSerializer.Deserialize(stream, SettingsCatalogJsonContext.Default.SettingsPageArray) ?? [];
        return [.. pages.Select(p => new AppEntry(p.Name, p.Uri, AppKind.Setting, p.Keywords))];
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SettingsPage[]))]
public sealed partial class SettingsCatalogJsonContext : JsonSerializerContext;
