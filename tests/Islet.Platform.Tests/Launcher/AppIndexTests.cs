using Islet.Core.Launcher;
using Islet.Platform.Launcher;

namespace Islet.Platform.Tests.Launcher;

public sealed class AppIndexTests
{
    [Fact]
    public void The_apps_folder_lists_desktop_and_packaged_apps()
    {
        List<AppEntry>? entries = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                entries = AppIndex.ReadAppsFolder();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(30)).ShouldBeTrue();
        failure.ShouldBeNull();

        entries.ShouldNotBeNull();
        entries.Count.ShouldBeGreaterThan(10);
        entries.ShouldContain(e => e.Kind == AppKind.Packaged && e.Target.Contains('!', StringComparison.Ordinal));
        entries.ShouldContain(e => e.Kind == AppKind.Desktop);
        entries.ShouldNotContain(e => e.Name.Contains("uninstall", StringComparison.OrdinalIgnoreCase));
        entries.Select(e => e.Name).ShouldBeUnique(StringComparer.OrdinalIgnoreCase);

        // Every Windows 11 PC has these three; each ranks first for its own name.
        foreach (var name in new[] { "Notepad", "Settings", "Microsoft Edge" })
        {
            Ranker.Rank(name, entries, new Dictionary<string, LaunchStats>(), DateTimeOffset.UtcNow)[0].Entry.Name.ShouldBe(name);
        }
    }
}
