using System.Text.Json.Serialization;
using Islet.Core.Island;

namespace Islet.Core.Settings;

/// <summary>
/// Root of settings.json. Records give value equality, so an update that changes nothing is detected.
/// Each milestone adds its own section. Properties use <c>set</c>, not <c>init</c>: the source-generated
/// reader assigns init properties even when a key is missing, which would wipe the defaults.
/// Treat instances as immutable and change them with <c>with</c>.
/// </summary>
public sealed record IsletSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public GeneralSettings General { get; set; } = new();

    public IslandSettings Island { get; set; } = new();

    public MusicSettings Music { get; set; } = new();

    public AgentSettings Agents { get; set; } = new();

    public ShortcutSettings Shortcuts { get; set; } = new();

    public Pet.PetSettings Pet { get; set; } = new();

    public Controls.ControlsSettings Controls { get; set; } = new();

    public SystemStatus.StatusSettings Status { get; set; } = new();

    public Calendar.CalendarSettings Calendar { get; set; } = new();

    public Notifications.NotificationSettings Notifications { get; set; } = new();

    public Clipboard.ClipboardSettings Clipboard { get; set; } = new();

    /// <summary>Returns a copy with out-of-range values pulled back into range.</summary>
    public IsletSettings Normalized() => this with
    {
        SchemaVersion = CurrentSchemaVersion,
        General = General with
        {
            StartDelaySeconds = Math.Clamp(General.StartDelaySeconds, 0, GeneralSettings.MaxStartDelaySeconds),
        },
        Island = (Island ?? new IslandSettings()).Normalized(),
        Music = Music ?? new MusicSettings(),
        Agents = (Agents ?? new AgentSettings()).Normalized(),
        Pet = (Pet ?? new Pet.PetSettings()).Normalized(),
        Controls = (Controls ?? new Controls.ControlsSettings()).Normalized(),
        Status = (Status ?? new SystemStatus.StatusSettings()).Normalized(),
        Calendar = (Calendar ?? new Calendar.CalendarSettings()).Normalized(),
        Notifications = (Notifications ?? new Notifications.NotificationSettings()).Normalized(),
        Clipboard = (Clipboard ?? new Clipboard.ClipboardSettings()).Normalized(),
    };
}

public sealed record AgentSettings
{
    public const int MinTimeoutSeconds = 10;
    public const int MaxTimeoutSeconds = 55;

    /// <summary>AGT-12: how long a card waits before the terminal prompt takes over (hook timeout is 60 s).</summary>
    public int DecisionTimeoutSeconds { get; set; } = 45;

    /// <summary>AGT-11: sounds per event type.</summary>
    public bool SoundOnDone { get; set; } = true;

    public bool SoundOnNeedsInput { get; set; } = true;

    public bool SoundOnError { get; set; } = true;

    /// <summary>AGT-17: days of agent history to keep.</summary>
    public int HistoryDays { get; set; } = 30;

    /// <summary>AGT-24: warn at 70% and 90% of the Claude account's 5-hour and weekly limits.</summary>
    public bool LimitWarnings { get; set; } = true;

    /// <summary>AGT-24: the owner's API-equivalent budgets in USD (0 = off).</summary>
    public int DailyBudgetUsd { get; set; }

    public int WeeklyBudgetUsd { get; set; }

    public AgentSettings Normalized() => this with
    {
        DecisionTimeoutSeconds = Math.Clamp(DecisionTimeoutSeconds, MinTimeoutSeconds, MaxTimeoutSeconds),
        HistoryDays = Math.Clamp(HistoryDays, 1, 365),
        DailyBudgetUsd = Math.Clamp(DailyBudgetUsd, 0, 100_000),
        WeeklyBudgetUsd = Math.Clamp(WeeklyBudgetUsd, 0, 100_000),
    };
}

/// <summary>CUS-11: the owner's shortcut chords by id ("" = off); missing ids use the defaults.</summary>
public sealed record ShortcutSettings
{
    public IReadOnlyDictionary<string, string> Chords { get; set; } = new Dictionary<string, string>();

    // Records compare collections by reference; compare contents so "no change" is detected.
    public bool Equals(ShortcutSettings? other) =>
        other is not null && Chords.Count == other.Chords.Count
        && Chords.All(c => other.Chords.TryGetValue(c.Key, out var o) && o == c.Value);

    public override int GetHashCode() => Chords.Count;
}

public sealed record MusicSettings
{
    /// <summary>MUS-08: fetch synced lyrics from LRCLIB. Network feature, off until the owner turns it on.</summary>
    public bool LyricsEnabled { get; set; }
}

public sealed record GeneralSettings
{
    public const int MaxStartDelaySeconds = 300;

    /// <summary>PLT-16: HKCU Run entry with --background.</summary>
    public bool StartWithWindows { get; set; }

    /// <summary>PLT-16: optional wait after sign-in before Islet starts its work.</summary>
    public int StartDelaySeconds { get; set; }

    /// <summary>PLT-20: when Islet runs lighter (Auto: battery below 20% or Windows Energy Saver).</summary>
    public Power.PowerSaverMode PowerSaver { get; set; } = Power.PowerSaverMode.Auto;

    /// <summary>PLT-12: look for a new release on GitHub once a day. Network feature, off until the owner turns it on.</summary>
    public bool CheckForUpdates { get; set; }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(IsletSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
