using Islet.App.Controls;
using Islet.App.Pet;
using Islet.App.Shell;
using Islet.Core.Activities;
using Islet.Core.Pet;

namespace Islet.App.Developer;

/// <summary>One developer-menu entry. Group null = top level of the Developer menu.</summary>
public sealed record DeveloperAction(string Id, string? Group, string Label, Action Run);

/// <summary>
/// SPEC §3.3 developer tools (DEBUG builds): the single list behind the tray's Developer menu and
/// the <c>--dev &lt;id&gt;</c> switch, so scripts exercise exactly what the menu items run.
/// </summary>
public sealed class DeveloperActions(IShell shell, PetController pet, PetReactions reactions, PowerControls power, IActivityEngine activities, Islet.App.Island.IslandController island)
{
    public const string HudId = "hud";

    public IReadOnlyList<DeveloperAction> All { get; } = Build(shell, pet, reactions, power, activities, island);

    public bool Run(string id)
    {
        var action = All.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
        action?.Run();
        return action is not null;
    }

    private static List<DeveloperAction> Build(IShell shell, PetController pet, PetReactions reactions, PowerControls power, IActivityEngine activities, Islet.App.Island.IslandController island)
    {
        var all = new List<DeveloperAction> { new(HudId, null, "Show HUD", shell.ToggleHud) };
        foreach (var priority in new[] { ActivityPriority.Critical, ActivityPriority.High, ActivityPriority.Normal, ActivityPriority.Low, ActivityPriority.Ambient })
        {
            all.Add(new($"post-{priority.ToString().ToLowerInvariant()}", "Post activity", priority.ToString(), () => shell.PostTestActivity(priority)));
        }

        foreach (var mood in Enum.GetValues<PetMood>())
        {
            all.Add(new($"pet-mood-{mood.ToString().ToLowerInvariant()}", "Pet mood", mood.ToString(), () => pet.ForceMood(mood)));
        }

        foreach (var (id, label, reading) in new (string, string, BatteryReading)[]
        {
            ("battery-15", "15%, on battery", new(15, false)),
            ("battery-4", "4%, on battery", new(4, false)),
            ("battery-plugged", "Plugged in", new(40, true)),
            ("battery-full", "Full", new(100, true)),
        })
        {
            all.Add(new(id, "Fake battery", label, () =>
            {
                reactions.FakeBattery(reading);
                power.Fake(reading);
            }));
        }

        // The same island items the Controls services post, so the island and the pet react as for real.
        foreach (var (id, label, activity) in new (string, string, ActivityRequest)[]
        {
            ("event-headphones-on", "Headphones connected", new(PetActivityReactions.HeadphonesId, "controls", ActivityPriority.Normal, "Headphones connected", "Test buds", "\uE7F6", "#2FD3C0", TimeSpan.FromSeconds(3), CoalesceKey: PetActivityReactions.HeadphonesId)),
            ("event-headphones-off", "Headphones disconnected", new(PetActivityReactions.HeadphonesId, "controls", ActivityPriority.Normal, "Headphones disconnected", "Now playing on Speakers", "\uE7F6", "#FFB020", TimeSpan.FromSeconds(3.5), CoalesceKey: PetActivityReactions.HeadphonesId)),
            ("event-usb-in", "USB drive connected", new(PetActivityReactions.UsbId + ".Test drive", "usb", ActivityPriority.Normal, "Test drive connected", "USB drive", "\uE88E", "#2FD3C0", TimeSpan.FromSeconds(3))),
            ("event-usb-out", "USB drive removed", new(PetActivityReactions.UsbId + ".Test drive", "usb", ActivityPriority.Normal, "Test drive removed", null, "\uE88E", null, TimeSpan.FromSeconds(3))),
            ("event-offline", "Offline", new(PetActivityReactions.NetworkId, "network", ActivityPriority.Normal, "You're offline", null, "\uEB5E", "#FFB020", TimeSpan.FromSeconds(3))),
            ("event-online", "Back online", new(PetActivityReactions.NetworkId, "network", ActivityPriority.Low, "Back online", "Wi-Fi · Test", "\uE701", null, TimeSpan.FromSeconds(3))),
        })
        {
            all.Add(new(id, "Fake device event", label, () => activities.Post(activity)));
        }

        foreach (var mode in new[] { "music", "agents", "controls", "status", "calendar" })
        {
            all.Add(new($"open-{mode}", "Open island on", mode, () => island.Open(mode)));
        }

        all.Add(new("pet-hot", null, "Pet: hot CPU", reactions.FakeHot));
        all.Add(new("crash", null, "Crash now", shell.CrashNow));
        return all;
    }
}
