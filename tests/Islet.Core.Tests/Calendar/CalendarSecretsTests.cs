using Islet.Core.Calendar;
using Islet.Core.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.Calendar;

/// <summary>
/// M7 rule: a calendar's secret address lives only in Credential Manager. Settings keep a feed's
/// name, colour and id, so nothing written to settings.json can hold the address.
/// </summary>
public sealed class CalendarSecretsTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_feed_in_settings_has_nowhere_to_hold_its_address()
    {
        // Only these, all harmless (SecretName is derived from the id); a new property needs the same scrutiny.
        typeof(CalendarFeed).GetProperties().Select(p => p.Name).Order().ShouldBe(["Color", "Enabled", "Id", "Name", "SecretName"]);
    }

    [Fact]
    public void Settings_json_with_feeds_contains_no_address()
    {
        var service = new SettingsService(_temp.Paths, NullLogger<SettingsService>.Instance);
        service.Load();
        service.Update(s => s with { Calendar = s.Calendar with { Feeds = [new CalendarFeed { Id = "abc123", Name = "Work" }] } });

        var json = File.ReadAllText(_temp.Paths.SettingsFile);
        json.ShouldContain("Work");
        json.ShouldNotContain("http", Case.Insensitive);
        json.ShouldNotContain("webcal", Case.Insensitive);
        json.ShouldNotContain("private-", Case.Insensitive);
    }
}
