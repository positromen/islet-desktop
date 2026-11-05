using Islet.App.Motion;
using Islet.App.Music;
using Islet.Core.Island;

namespace Islet.App.Island.Modes;

/// <summary>Every island mode Islet knows. Real modes replace placeholders milestone by milestone.</summary>
public sealed class IslandModuleCatalog(MusicService music, RenderLoop renderLoop, Agents.AgentHub agents, ControlsServices controls, SystemStatus.SystemSampler sampler, Islet.Core.Settings.ISettingsService settings, SystemStatus.DashboardService dashboard, Calendar.CalendarService calendar, Timers.TimerService timers, Shell.IShell shell, Agents.ClaudeUsageService usage, IServiceProvider services)
{
    public IReadOnlyList<IslandModuleRegistration> Registrations =>
    [
        new("music", 1, () => new MusicModule(music, renderLoop)),
        new("agents", 2, () => new AgentsModule(agents, usage, Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Agents.UsageTracker>(services))),
        new("controls", 3, () => new ControlsModule(controls)),
        new("status", 4, () => new StatusModule(sampler, settings, dashboard)),

        // Resolved when used: the pet itself depends on the island.
        new("pet", 4, () => new PetModule(() => Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Pet.PetController>(services))),
        new("calendar", 5, () => new CalendarModule(calendar, timers, shell)),
        new("tools", 6, () => new ToolsModule(((App)System.Windows.Application.Current).ToolsActions(), Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Tools.CurrencyService>(services), Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Tools.ColorPickerService>(services), Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Launcher.LauncherService>(services))),
        new("shelf", 7, () => new ShelfModule(Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Shelf.ShelfService>(services), paths => ((App)System.Windows.Application.Current).SendToPhone(paths))),
        .. PlaceholderModule.Registrations.Where(r => r.Id is not ("music" or "controls" or "status" or "calendar")),
    ];
}
