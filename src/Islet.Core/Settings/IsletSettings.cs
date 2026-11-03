using System.Text.Json.Serialization;

namespace Islet.Core.Settings;

/// <summary>
/// Root of settings.json. Records give value equality, so an update that changes nothing is detected.
/// Each milestone adds its own section.
/// </summary>
public sealed record IsletSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public GeneralSettings General { get; init; } = new();

    /// <summary>Returns a copy with out-of-range values pulled back into range.</summary>
    public IsletSettings Normalized() => this with
    {
        SchemaVersion = CurrentSchemaVersion,
        General = General with
        {
            StartDelaySeconds = Math.Clamp(General.StartDelaySeconds, 0, GeneralSettings.MaxStartDelaySeconds),
        },
    };
}

public sealed record GeneralSettings
{
    public const int MaxStartDelaySeconds = 300;

    /// <summary>PLT-16: HKCU Run entry with --background.</summary>
    public bool StartWithWindows { get; init; }

    /// <summary>PLT-16: optional wait after sign-in before Islet starts its work.</summary>
    public int StartDelaySeconds { get; init; }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(IsletSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
